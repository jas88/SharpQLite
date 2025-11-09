using System;
using System.Linq;
using SharpQLite.Vdbe;
using Xunit;

namespace SharpQLite.Vdbe.Tests
{
    /// <summary>
    /// Comprehensive tests for MemoryCell functionality
    /// </summary>
    public class MemoryCellTests
    {
        [Fact]
        public void MemoryCell_CanBeCreated()
        {
            // Arrange & Act
            var cell = new MemoryCell();

            // Assert
            Assert.True(cell.IsNull);
            Assert.Equal(MemType.Null, cell.Type);
            Assert.Equal(0, cell.Length);
        }

        [Theory]
        [InlineData(sbyte.MinValue)]
        [InlineData(sbyte.MaxValue)]
        [InlineData(0)]
        [InlineData(42)]
        [InlineData(-42)]
        public void MemoryCell_SetInt8_SetsCorrectValue(sbyte value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetInt8(value);

            // Assert
            Assert.Equal(MemType.Int8, cell.Type);
            Assert.Equal(value, cell.AsInt64());
            Assert.Equal(value, cell.AsDouble());
        }

        [Theory]
        [InlineData(short.MinValue)]
        [InlineData(short.MaxValue)]
        [InlineData(0)]
        [InlineData(12345)]
        [InlineData(-12345)]
        public void MemoryCell_SetInt16_SetsCorrectValue(short value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetInt16(value);

            // Assert
            Assert.Equal(MemType.Int16, cell.Type);
            Assert.Equal(value, cell.AsInt64());
            Assert.Equal(value, cell.AsDouble());
        }

        [Theory]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        [InlineData(0)]
        [InlineData(2147483647)]
        [InlineData(-2147483648)]
        public void MemoryCell_SetInt32_SetsCorrectValue(int value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetInt32(value);

            // Assert
            Assert.Equal(MemType.Int32, cell.Type);
            Assert.Equal(value, cell.AsInt64());
            Assert.Equal(value, cell.AsDouble());
        }

        [Theory]
        [InlineData(long.MinValue)]
        [InlineData(long.MaxValue)]
        [InlineData(0L)]
        [InlineData(9223372036854775807L)]
        [InlineData(-9223372036854775808L)]
        public void MemoryCell_SetInt64_SetsCorrectValue(long value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetInt64(value);

            // Assert
            Assert.Equal(MemType.Int64, cell.Type);
            Assert.Equal(value, cell.AsInt64());
            Assert.Equal(value, cell.AsDouble());
        }

        [Theory]
        [InlineData(0.0f)]
        [InlineData(1.5f)]
        [InlineData(-3.14f)]
        [InlineData(float.MaxValue)]
        [InlineData(float.MinValue)]
        public void MemoryCell_SetFloat_SetsCorrectValue(float value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetFloat(value);

            // Assert
            Assert.Equal(MemType.Float, cell.Type);
            Assert.Equal(value, cell.AsDouble(), 4); // 4 decimal places precision
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(3.14159265359)]
        [InlineData(-2.71828182846)]
        [InlineData(double.MaxValue)]
        [InlineData(double.MinValue)]
        public void MemoryCell_SetDouble_SetsCorrectValue(double value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetDouble(value);

            // Assert
            Assert.Equal(MemType.Double, cell.Type);
            Assert.Equal(value, cell.AsDouble());
        }

        [Theory]
        [InlineData("")]
        [InlineData("Hello, World!")]
        [InlineData("Unicode: ñáéíóúñ")]
        [InlineData("Special chars: !@#$%^&*()")]
        public void MemoryCell_SetString_SetsCorrectValue(string value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetString(value);

            // Assert
            Assert.Equal(MemType.String, cell.Type);
            Assert.Equal(value, cell.AsString());
            Assert.Equal(value.Length, cell.Length);
        }

        [Fact]
        public void MemoryCell_SetBlob_SetsCorrectValue()
        {
            // Arrange
            var cell = new MemoryCell();
            var data = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 };

            // Act
            cell.SetBlob(data);

            // Assert
            Assert.Equal(MemType.Blob, cell.Type);
            Assert.True(data.SequenceEqual(cell.AsBlob()));
            Assert.Equal(data.Length, cell.Length);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MemoryCell_SetBoolean_SetsCorrectValue(bool value)
        {
            // Arrange
            var cell = new MemoryCell();

            // Act
            cell.SetBoolean(value);

            // Assert
            Assert.Equal(MemType.Boolean, cell.Type);
            Assert.Equal(value, cell.AsBoolean());
            Assert.Equal(value ? 1 : 0, cell.AsInt64());
        }

        [Fact]
        public void MemoryCell_SetZero_SetsCorrectValue()
        {
            // Arrange
            var cell = new MemoryCell();
            var length = 10;

            // Act
            cell.SetZero(length);

            // Assert
            Assert.Equal(MemType.Blob, cell.Type);
            Assert.Equal(length, cell.Length);
            Assert.True(cell.IsZero);
            Assert.True(cell.AsBlob().All(b => b == 0));
        }

        [Fact]
        public void MemoryCell_CopyFrom_CopiesValueCorrectly()
        {
            // Arrange
            var source = new MemoryCell();
            source.SetInt64(42);
            var target = new MemoryCell();

            // Act
            target.CopyFrom(source);

            // Assert
            Assert.Equal(source.Type, target.Type);
            Assert.Equal(source.AsInt64(), target.AsInt64());
        }

        [Fact]
        public void MemoryCell_MoveFrom_MovesValueCorrectly()
        {
            // Arrange
            var source = new MemoryCell();
            source.SetInt64(42);
            var target = new MemoryCell();

            // Act
            target.MoveFrom(source);

            // Assert
            Assert.Equal(MemType.Int64, target.Type);
            Assert.Equal(42, target.AsInt64());
            Assert.True(source.IsNull); // Source should be null after move
        }

        [Fact]
        public void MemoryCell_SerializeDeserialize_PreservesValue()
        {
            // Arrange
            var original = new MemoryCell();
            original.SetString("Test string");

            // Act
            var serialized = original.Serialize();
            var deserialized = MemoryCell.Deserialize(serialized);

            // Assert
            Assert.Equal(original.Type, deserialized.Type);
            Assert.Equal(original.AsString(), deserialized.AsString());
        }

        [Theory]
        [InlineData(1, 1, 0)]
        [InlineData(1, 2, -1)]
        [InlineData(2, 1, 1)]
        [InlineData(2, 2, 0)]
        [InlineData(-1, -2, 1)]
        public void MemoryCell_CompareTo_WorksCorrectly(long left, long right, int expected)
        {
            // Arrange
            var leftCell = new MemoryCell();
            var rightCell = new MemoryCell();
            leftCell.SetInt64(left);
            rightCell.SetInt64(right);

            // Act
            var result = leftCell.CompareTo(rightCell);

            // Assert
            Assert.Equal(expected, Math.Sign(result));
        }

        [Theory]
        [InlineData("apple", "banana", -1)]
        [InlineData("banana", "apple", 1)]
        [InlineData("cherry", "cherry", 0)]
        [InlineData("", "test", -1)]
        [InlineData("test", "", 1)]
        public void MemoryCell_StringCompareTo_WorksCorrectly(string left, string right, int expected)
        {
            // Arrange
            var leftCell = new MemoryCell();
            var rightCell = new MemoryCell();
            leftCell.SetString(left);
            rightCell.SetString(right);

            // Act
            var result = leftCell.CompareTo(rightCell);

            // Assert
            Assert.Equal(expected, Math.Sign(result));
        }

        [Theory]
        [InlineData(Affinity.Integer, MemType.Int64, MemType.Int64)]
        [InlineData(Affinity.Real, MemType.Int64, MemType.Double)]
        [InlineData(Affinity.Text, MemType.Int64, MemType.String)]
        [InlineData(Affinity.Blob, MemType.Int64, MemType.Blob)]
        public void MemoryCell_ApplyAffinity_ConvertsCorrectly(Affinity affinity, MemType originalType, MemType expectedType)
        {
            // Arrange
            var cell = new MemoryCell();
            switch (originalType)
            {
                case MemType.Int64:
                    cell.SetInt64(42);
                    break;
                case MemType.Double:
                    cell.SetDouble(3.14);
                    break;
                case MemType.String:
                    cell.SetString("test");
                    break;
                case MemType.Blob:
                    cell.SetBlob(new byte[] { 1, 2, 3 });
                    break;
            }

            // Act
            cell.ApplyAffinity(affinity);

            // Assert
            Assert.Equal(expectedType, cell.Type);
        }

        [Fact]
        public void MemoryCell_GetHashCode_ConsistentForSameValue()
        {
            // Arrange
            var cell1 = new MemoryCell();
            var cell2 = new MemoryCell();
            cell1.SetInt64(42);
            cell2.SetInt64(42);

            // Act
            var hash1 = cell1.GetHashCode();
            var hash2 = cell2.GetHashCode();

            // Assert
            Assert.Equal(hash1, hash2);
        }

        [Fact]
        public void MemoryCell_Equals_WorksCorrectly()
        {
            // Arrange
            var cell1 = new MemoryCell();
            var cell2 = new MemoryCell();
            var cell3 = new MemoryCell();
            cell1.SetInt64(42);
            cell2.SetInt64(42);
            cell3.SetInt64(43);

            // Act & Assert
            Assert.True(cell1.Equals(cell2));
            Assert.False(cell1.Equals(cell3));
            Assert.True(cell1 == cell2);
            Assert.False(cell1 == cell3);
        }

        [Fact]
        public void MemoryCell_ToString_ReturnsCorrectRepresentation()
        {
            // Arrange & Act & Assert
            var nullCell = new MemoryCell();
            nullCell.SetNull();
            Assert.Equal("NULL", nullCell.ToString());

            var intCell = new MemoryCell();
            intCell.SetInt64(42);
            Assert.Equal("42", intCell.ToString());

            var stringCell = new MemoryCell();
            stringCell.SetString("test");
            Assert.Equal("\"test\"", stringCell.ToString());

            var boolCell = new MemoryCell();
            boolCell.SetBoolean(true);
            Assert.Equal("TRUE", boolCell.ToString());
        }

        [Fact]
        public void MemoryCell_Dispose_CleansUpResources()
        {
            // Arrange
            var cell = new MemoryCell();
            cell.SetString("test");

            // Act & Assert - Should not throw
            cell.Dispose();
            Assert.True(cell.IsNull);
        }
    }
}