using System;
using System.Threading.Tasks;
using SharpQLite.BTree;
using Xunit;

namespace SharpQLite.BTree.Tests
{
    /// <summary>
    /// Comprehensive unit tests for BtCursor functionality
    /// </summary>
    public class BTreeCursorTests
    {
        private const int TestPageSize = 4096;

        [Fact]
        public void CreateInvalid_ValidRootPage_CreatesInvalidCursor()
        {
            // Arrange & Act
            var cursor = BtCursor.CreateInvalid();

            // Assert
            Assert.False(cursor.IsValid);
            Assert.Equal(CursorState.Invalid, cursor.State);
            Assert.Equal(Pgno.First, cursor.RootPage);
        }

        [Fact]
        public void CreateAtBeginning_EmptyPage_CreatesAtBeginningCursor()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var cursor = BtCursor.CreateAtBeginning(page);

            // Assert
            Assert.Equal(CursorState.AtBeginning, cursor.State);
            Assert.Equal(page, cursor.Page);
        }

        [Fact]
        public void CreateAtBeginning_NonEmptyPage_CreatesValidCursor()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var cursor = BtCursor.CreateAtBeginning(page);

            // Assert
            Assert.True(cursor.IsValid);
            Assert.Equal(0, cursor.CellIndex);
            Assert.Equal(CursorState.Valid, cursor.State);
        }

        [Fact]
        public void CreateAtEnd_EmptyPage_CreatesAtEndCursor()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var cursor = BtCursor.CreateAtEnd(page);

            // Assert
            Assert.Equal(CursorState.AtEnd, cursor.State);
            Assert.Equal(page, cursor.Page);
        }

        [Fact]
        public void CreateAtEnd_NonEmptyPage_CreatesValidCursor()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var cursor = BtCursor.CreateAtEnd(page);

            // Assert
            Assert.True(cursor.IsValid);
            Assert.Equal(page.CellCount - 1, cursor.CellIndex);
            Assert.Equal(CursorState.Valid, cursor.State);
        }

        [Fact]
        public void CreateAtBeginning_InvalidPage_ThrowsArgumentException()
        {
            // Arrange
            var invalidPage = new BTreePage();

            // Act & Assert
            Assert.Throws<ArgumentException>(() => BtCursor.CreateAtBeginning(invalidPage));
        }

        [Fact]
        public void MoveNext_ValidCursor_MovesToNextPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);

            // Act
            var nextCursor = cursor.MoveNext();

            // Assert
            Assert.True(nextCursor.IsValid);
            Assert.Equal(1, nextCursor.CellIndex);
        }

        [Fact]
        public void MoveNext_AtLastPosition_ReturnsAtEndCursor()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, page.CellCount - 1, CursorState.Valid);

            // Act
            var nextCursor = cursor.MoveNext();

            // Assert
            Assert.Equal(CursorState.AtEnd, nextCursor.State);
            Assert.Equal(page.CellCount - 1, nextCursor.CellIndex);
        }

        [Fact]
        public void MoveNext_AtBeginning_MovesToFirstValid()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, -1, CursorState.AtBeginning);

            // Act
            var nextCursor = cursor.MoveNext();

            // Assert
            Assert.True(nextCursor.IsValid);
            Assert.Equal(0, nextCursor.CellIndex);
        }

        [Fact]
        public void MoveNext_InvalidCursor_ThrowsInvalidOperationException()
        {
            // Arrange
            var cursor = new BtCursor(new BTreePage(), -1, CursorState.Invalid);

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => cursor.MoveNext());
        }

        [Fact]
        public void MovePrevious_ValidCursor_MovesToPreviousPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 1, CursorState.Valid);

            // Act
            var prevCursor = cursor.MovePrevious();

            // Assert
            Assert.True(prevCursor.IsValid);
            Assert.Equal(0, prevCursor.CellIndex);
        }

        [Fact]
        public void MovePrevious_AtFirstPosition_ReturnsAtBeginningCursor()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);

            // Act
            var prevCursor = cursor.MovePrevious();

            // Assert
            Assert.Equal(CursorState.AtBeginning, prevCursor.State);
            Assert.Equal(0, prevCursor.CellIndex);
        }

        [Fact]
        public void MovePrevious_AtEnd_MovesToLastValid()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, page.CellCount - 1, CursorState.AtEnd);

            // Act
            var prevCursor = cursor.MovePrevious();

            // Assert
            Assert.True(prevCursor.IsValid);
            Assert.Equal(page.CellCount - 1, prevCursor.CellIndex);
        }

        [Fact]
        public void MoveFirst_ValidPage_MovesToFirstPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 2, CursorState.Valid);

            // Act
            var firstCursor = cursor.MoveFirst();

            // Assert
            Assert.True(firstCursor.IsValid);
            Assert.Equal(0, firstCursor.CellIndex);
        }

        [Fact]
        public void MoveLast_ValidPage_MovesToLastPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);

            // Act
            var lastCursor = cursor.MoveLast();

            // Assert
            Assert.True(lastCursor.IsValid);
            Assert.Equal(page.CellCount - 1, lastCursor.CellIndex);
        }

        [Fact]
        public void MoveTo_ValidIndex_MovesToSpecifiedPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);
            const int targetIndex = 2;

            // Act
            var movedCursor = cursor.MoveTo(targetIndex);

            // Assert
            Assert.True(movedCursor.IsValid);
            Assert.Equal(targetIndex, movedCursor.CellIndex);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(10)]
        public void MoveTo_InvalidIndex_ThrowsArgumentOutOfRangeException(int index)
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);

            // Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(() => cursor.MoveTo(index));
        }

        [Fact]
        public void MoveToPage_ValidPage_MovesToNewPage()
        {
            // Arrange
            var page1 = CreatePageWithCells();
            var page2 = CreatePageWithCells();
            var cursor = new BtCursor(page1, 0, CursorState.Valid);

            // Act
            var movedCursor = cursor.MoveToPage(page2, 1);

            // Assert
            Assert.Equal(page2, movedCursor.Page);
            Assert.Equal(1, movedCursor.CellIndex);
            Assert.True(movedCursor.IsValid);
        }

        [Fact]
        public void MoveToPage_InvalidPage_ThrowsArgumentException()
        {
            // Arrange
            var page1 = CreatePageWithCells();
            var invalidPage = new BTreePage();
            var cursor = new BtCursor(page1, 0, CursorState.Valid);

            // Act & Assert
            Assert.Throws<ArgumentException>(() => cursor.MoveToPage(invalidPage));
        }

        [Fact]
        public void Search_ExistingKey_ReturnsExactMatch()
        {
            // Arrange
            var page = CreatePageWithOrderedCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);
            var searchKey = CreateTestKey(1); // Second key

            // Act
            var (result, foundCursor) = cursor.Search(searchKey);

            // Assert
            Assert.Equal(BTreeSearchResult.Exact, result);
            Assert.True(foundCursor.IsValid);
        }

        [Fact]
        public void Search_NonExistingKey_ReturnsInsertionPoint()
        {
            // Arrange
            var page = CreatePageWithOrderedCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);
            var searchKey = CreateTestKey(99); // Non-existent key

            // Act
            var (result, foundCursor) = cursor.Search(searchKey);

            // Assert
            Assert.Equal(BTreeSearchResult.InsertionPoint, result);
            Assert.True(foundCursor.IsValid || foundCursor.State == CursorState.AtEnd);
        }

        [Fact]
        public void Search_InvalidPage_ThrowsInvalidOperationException()
        {
            // Arrange
            var cursor = new BtCursor(new BTreePage(), -1, CursorState.Invalid);
            var searchKey = CreateTestKey(1);

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => cursor.Search(searchKey));
        }

        [Fact]
        public void MoveFirstInTree_LeafPage_ReturnsFirstPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 2, CursorState.Valid);

            // Act
            var firstCursor = cursor.MoveFirstInTree();

            // Assert
            Assert.True(firstCursor.IsValid);
            Assert.Equal(0, firstCursor.CellIndex);
        }

        [Fact]
        public void MoveLastInTree_LeafPage_ReturnsLastPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);

            // Act
            var lastCursor = cursor.MoveLastInTree();

            // Assert
            Assert.True(lastCursor.IsValid);
            Assert.Equal(page.CellCount - 1, lastCursor.CellIndex);
        }

        [Fact]
        public void SearchInTree_ValidKey_ReturnsCorrectResult()
        {
            // Arrange
            var page = CreatePageWithOrderedCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);
            var searchKey = CreateTestKey(1);

            // Act
            var (result, foundCursor) = cursor.SearchInTree(searchKey, LoadTestPage);

            // Assert
            Assert.True(result == BTreeSearchResult.Exact || result == BTreeSearchResult.InsertionPoint);
        }

        [Fact]
        public void SearchInTree_NullPageLoader_ThrowsArgumentNullException()
        {
            // Arrange
            var cursor = BtCursor.CreateInvalid();
            var searchKey = CreateTestKey(1);

            // Act & Assert
            Assert.Throws<ArgumentNullException>(() => cursor.SearchInTree(searchKey, null));
        }

        [Fact]
        public void SearchRange_ValidRange_ReturnsCursorInRange()
        {
            // Arrange
            var page = CreatePageWithOrderedCells();
            var cursor = new BtCursor(page, 0, CursorState.Valid);
            var startKey = CreateTestKey(0);
            var endKey = CreateTestKey(2);

            // Act
            var rangeCursor = cursor.SearchRange(startKey, endKey, LoadTestPage);

            // Assert
            Assert.True(rangeCursor.IsValid || rangeCursor.State == CursorState.Invalid);
        }

        [Fact]
        public void CreateBookmark_ValidCursor_CreatesValidBookmark()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 1, CursorState.Valid);

            // Act
            var bookmark = cursor.CreateBookmark();

            // Assert
            Assert.NotNull(bookmark);
            Assert.True(bookmark.IsValid);
            Assert.Equal(1, bookmark.CellIndex);
            Assert.Equal(cursor.RootPage, bookmark.RootPage);
        }

        [Fact]
        public void CreateBookmark_InvalidCursor_ThrowsInvalidOperationException()
        {
            // Arrange
            var cursor = BtCursor.CreateInvalid();

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => cursor.CreateBookmark());
        }

        [Fact]
        public void RestoreFromBookmark_ValidBookmark_RestoresPosition()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 1, CursorState.Valid);
            var bookmark = cursor.CreateBookmark();

            // Act
            var restoredCursor = cursor.RestoreFromBookmark(bookmark, LoadTestPage);

            // Assert
            Assert.True(restoredCursor.IsValid);
            Assert.Equal(bookmark.CellIndex, restoredCursor.CellIndex);
        }

        [Fact]
        public void RestoreFromBookmark_NullBookmark_ThrowsArgumentNullException()
        {
            // Arrange
            var cursor = BtCursor.CreateInvalid();

            // Act & Assert
            Assert.Throws<ArgumentNullException>(() => cursor.RestoreFromBookmark(null, LoadTestPage));
        }

        [Fact]
        public void Equality_SameCursor_ReturnsTrue()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor1 = new BtCursor(page, 1, CursorState.Valid, Pgno.First);
            var cursor2 = new BtCursor(page, 1, CursorState.Valid, Pgno.First);

            // Act & Assert
            Assert.True(cursor1.Equals(cursor2));
            Assert.True(cursor1 == cursor2);
        }

        [Fact]
        public void Equality_DifferentCursors_ReturnsFalse()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor1 = new BtCursor(page, 1, CursorState.Valid);
            var cursor2 = new BtCursor(page, 2, CursorState.Valid);

            // Act & Assert
            Assert.False(cursor1.Equals(cursor2));
            Assert.True(cursor1 != cursor2);
        }

        [Fact]
        public void GetHashCode_ValidCursor_ReturnsConsistentValue()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 1, CursorState.Valid);

            // Act
            var hash1 = cursor.GetHashCode();
            var hash2 = cursor.GetHashCode();

            // Assert
            Assert.Equal(hash1, hash2);
        }

        [Fact]
        public void ToString_ValidCursor_ReturnsInformativeString()
        {
            // Arrange
            var page = CreatePageWithCells();
            var cursor = new BtCursor(page, 1, CursorState.Valid);

            // Act
            var result = cursor.ToString();

            // Assert
            Assert.Contains("BtCursor", result);
            Assert.Contains("LeafTable", result);
            Assert.Contains("1", result);
        }

        #region Helper Methods

        private static BTreePage CreatePageWithCells()
        {
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var cellData = CreateTestCellData();

            // Add a few cells
            for (int i = 0; i < 3; i++)
            {
                page = page.AddCell(cellData);
            }

            return page;
        }

        private static BTreePage CreatePageWithOrderedCells()
        {
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Add cells with ordered keys
            for (int i = 0; i < 3; i++)
            {
                var key = CreateTestKey(i);
                var payload = CreateTestPayload(i);
                var cellData = page.CreateCellWithPayload(key, payload);
                page = page.AddCell(cellData.Span);
            }

            return page;
        }

        private static byte[] CreateTestCellData()
        {
            return new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 };
        }

        private static byte[] CreateTestKey(int index)
        {
            return new byte[] { (byte)index, 0x20, 0x30, 0x40 };
        }

        private static byte[] CreateTestPayload(int index)
        {
            return new byte[] { (byte)(index + 0xA0), 0xB0, 0xC0, 0xD0, 0xE0, 0xF0 };
        }

        private static BTreePage LoadTestPage(Pgno pageNumber)
        {
            // Simple mock page loader for testing
            return BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
        }

        #endregion
    }
}