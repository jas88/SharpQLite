using System;
using System.Buffers;
using System.Linq;
using SharpQLite.BTree;
using Xunit;

namespace SharpQLite.BTree.Tests
{
    /// <summary>
    /// Comprehensive unit tests for BTreePage functionality
    /// </summary>
    public class BTreePageTests
    {
        private const int TestPageSize = 4096;

        [Fact]
        public void CreateEmpty_ValidParameters_CreatesValidPage()
        {
            // Arrange & Act
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Assert
            Assert.True(page.IsValid);
            Assert.Equal(TestPageSize, page.PageSize);
            Assert.Equal(PageType.LeafTable, page.PageType);
            Assert.Equal(0u, page.CellCount);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(511)]
        [InlineData(65537)]
        public void CreateEmpty_InvalidPageSize_ThrowsArgumentOutOfRangeException(int pageSize)
        {
            // Arrange & Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                BTreePage.CreateEmpty(PageType.LeafTable, pageSize));
        }

        [Fact]
        public void CreateEmpty_WithInitialCells_CreatesPageWithCells()
        {
            // Arrange
            const int initialCells = 5;

            // Act
            var page = BTreePage.CreateEmpty(PageType.LeafIndex, TestPageSize, initialCells);

            // Assert
            Assert.Equal((ushort)initialCells, page.CellCount);
            Assert.Equal(PageType.LeafIndex, page.PageType);
        }

        [Fact]
        public void FromData_ValidData_CreatesValidPage()
        {
            // Arrange
            var data = CreateTestPageData(PageType.InteriorTable);

            // Act
            var page = BTreePage.FromData(data, TestPageSize);

            // Assert
            Assert.True(page.IsValid);
            Assert.Equal(TestPageSize, page.PageSize);
            Assert.Equal(PageType.InteriorTable, page.PageType);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(100)]
        [InlineData(TestPageSize - 1)]
        public void FromData_InvalidDataLength_ThrowsArgumentException(int dataLength)
        {
            // Arrange
            var data = new byte[dataLength];

            // Act & Assert
            Assert.Throws<ArgumentException>(() =>
                BTreePage.FromData(data, TestPageSize));
        }

        [Fact]
        public void CreateMutableCopy_ValidPage_CreatesIndependentCopy()
        {
            // Arrange
            var original = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var copy = original.CreateMutableCopy();

            // Assert
            Assert.True(copy.IsValid);
            Assert.Equal(original.PageSize, copy.PageSize);
            Assert.Equal(original.PageType, copy.PageType);
            Assert.Equal(original.CellCount, copy.CellCount);

            // Verify independence
            Assert.NotSame(original.Data, copy.Data);
        }

        [Fact]
        public void CreateMutableCopy_InvalidPage_ThrowsException()
        {
            // Arrange
            var invalidPage = new BTreePage();

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => invalidPage.CreateMutableCopy());
        }

        [Fact]
        public void GetCellPointers_EmptyPage_ReturnsEmptySpan()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var pointers = page.GetCellPointers();

            // Assert
            Assert.True(pointers.IsEmpty);
        }

        [Fact]
        public void GetCellPointers_NonEmptyPage_ReturnsValidPointers()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var pointers = page.GetCellPointers();

            // Assert
            Assert.Equal(page.CellCount, pointers.Length);
        }

        [Fact]
        public void GetCellPointer_ValidIndex_ReturnsCorrectPointer()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var pointer = page.GetCellPointer(0);

            // Assert
            Assert.True(pointer > 0);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(10)]
        public void GetCellPointer_InvalidIndex_ThrowsArgumentOutOfRangeException(int index)
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(() => page.GetCellPointer(index));
        }

        [Fact]
        public void SetCellPointer_ValidIndex_UpdatesPointer()
        {
            // Arrange
            var page = CreatePageWithCells();
            const ushort newPointer = 1234;

            // Act
            var updatedPage = page.SetCellPointer(0, newPointer);

            // Assert
            Assert.Equal(newPointer, updatedPage.GetCellPointer(0));
        }

        [Fact]
        public void AddCell_ValidData_AddsCellToPage()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var cellData = CreateTestCellData();

            // Act
            var updatedPage = page.AddCell(cellData);

            // Assert
            Assert.Equal(page.CellCount + 1, updatedPage.CellCount);
            Assert.True(updatedPage.FreeBytes < page.FreeBytes);
        }

        [Fact]
        public void AddCell_InsufficientSpace_ThrowsInvalidOperationException()
        {
            // Arrange
            var page = CreateFullPage();
            var cellData = CreateTestCellData();

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => page.AddCell(cellData));
        }

        [Fact]
        public void RemoveCell_ValidIndex_RemovesCellFromPage()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var updatedPage = page.RemoveCell(0);

            // Assert
            Assert.Equal(page.CellCount - 1, updatedPage.CellCount);
            Assert.True(updatedPage.FreeBytes > page.FreeBytes);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(10)]
        public void RemoveCell_InvalidIndex_ThrowsArgumentOutOfRangeException(int index)
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(() => page.RemoveCell(index));
        }

        [Fact]
        public void SplitPage_ValidSplitPoint_CreatesTwoPages()
        {
            // Arrange
            var page = CreatePageWithCells();
            const int splitPoint = 2;

            // Act
            var (leftPage, rightPage) = page.SplitPage(splitPoint);

            // Assert
            Assert.True(leftPage.IsValid);
            Assert.True(rightPage.IsValid);
            Assert.Equal(splitPoint, leftPage.CellCount);
            Assert.Equal(page.CellCount - splitPoint, rightPage.CellCount);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        public void SplitPage_InvalidSplitPoint_ThrowsArgumentOutOfRangeException(int splitPoint)
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(() => page.SplitPage(splitPoint));
        }

        [Fact]
        public void ValidateStructure_ValidPage_ReturnsTrue()
        {
            // Arrange
            var page = CreatePageWithCells();

            // Act
            var isValid = page.ValidateStructure();

            // Assert
            Assert.True(isValid);
        }

        [Fact]
        public void ValidateStructure_InvalidPage_ReturnsFalse()
        {
            // Arrange
            var invalidPage = new BTreePage();

            // Act
            var isValid = invalidPage.ValidateStructure();

            // Assert
            Assert.False(isValid);
        }

        [Theory]
        [InlineData(100)]
        [InlineData(1000)]
        [InlineData(32768)]
        [InlineData(65536)]
        public void CalculateMaxLocalPayload_VariousSizes_ReturnsCorrectValue(int payloadSize)
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var maxLocal = page.CalculateMaxLocalPayload(payloadSize);

            // Assert
            Assert.True(maxLocal > 0);
            Assert.True(maxLocal <= payloadSize);
            Assert.True(maxLocal <= Constants.MaxLocalPayload);
        }

        [Theory]
        [InlineData(100)]
        [InlineData(1000)]
        [InlineData(4000)]
        [InlineData(32768)]
        public void DeterminePayloadStorage_VariousSizes_ReturnsCorrectStrategy(int payloadSize)
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var storage = page.DeterminePayloadStorage(payloadSize);

            // Assert
            Assert.True(Enum.IsDefined(typeof(PayloadStorage), storage));
        }

        [Fact]
        public void CreateCellWithPayload_ValidData_CreatesValidCell()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var key = CreateTestKey();
            var payload = CreateTestPayload();

            // Act
            var cellData = page.CreateCellWithPayload(key, payload);

            // Assert
            Assert.True(cellData.Length > 0);
            Assert.True(cellData.Length <= TestPageSize);
        }

        [Fact]
        public void Equality_SamePage_ReturnsTrue()
        {
            // Arrange
            var page1 = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var page2 = BTreePage.FromData(page1.Data, TestPageSize);

            // Act & Assert
            Assert.True(page1.Equals(page2));
            Assert.True(page1 == page2);
        }

        [Fact]
        public void Equality_DifferentPages_ReturnsFalse()
        {
            // Arrange
            var page1 = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var page2 = BTreePage.CreateEmpty(PageType.LeafIndex, TestPageSize);

            // Act & Assert
            Assert.False(page1.Equals(page2));
            Assert.True(page1 != page2);
        }

        [Fact]
        public void GetHashCode_ValidPage_ReturnsConsistentValue()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var hash1 = page.GetHashCode();
            var hash2 = page.GetHashCode();

            // Assert
            Assert.Equal(hash1, hash2);
        }

        [Fact]
        public void ToString_ValidPage_ReturnsInformativeString()
        {
            // Arrange
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);

            // Act
            var result = page.ToString();

            // Assert
            Assert.Contains("BTreePage", result);
            Assert.Contains("LeafTable", result);
            Assert.Contains("4096", result);
        }

        #region Helper Methods

        private static ReadOnlyMemory<byte> CreateTestPageData(PageType pageType)
        {
            var data = new byte[TestPageSize];
            data[0] = (byte)pageType;
            return data;
        }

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

        private static BTreePage CreateFullPage()
        {
            var page = BTreePage.CreateEmpty(PageType.LeafTable, TestPageSize);
            var cellData = CreateTestCellData();

            // Fill the page until no more space
            while (page.FreeBytes > cellData.Length + Constants.CellPointerSize)
            {
                page = page.AddCell(cellData);
            }

            return page;
        }

        private static byte[] CreateTestCellData()
        {
            return new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 };
        }

        private static byte[] CreateTestKey()
        {
            return new byte[] { 0x10, 0x20, 0x30, 0x40 };
        }

        private static byte[] CreateTestPayload()
        {
            return new byte[] { 0xA0, 0xB0, 0xC0, 0xD0, 0xE0, 0xF0 };
        }

        #endregion
    }
}