using System;
using Xunit;
using SharpQLite.Vdbe;

namespace SharpQLite.Core.Tests
{
    /// <summary>
    /// Unit tests for the Result type system
    /// </summary>
    public class ResultTypeTests
    {
        [Fact]
        public void Result_CanBeCreatedFromInt()
        {
            // Arrange & Act
            var result = new Result(Result.SQLITE_OK);

            // Assert
            Assert.Equal(Result.SQLITE_OK, result.Code);
            Assert.True(result.IsSuccess);
            Assert.False(result.IsError);
            Assert.True(result.IsOk);
            Assert.False(result.IsRow);
            Assert.False(result.IsDone);
        }

        [Fact]
        public void Result_PredefinedInstances_WorkCorrectly()
        {
            // Test OK
            Assert.True(Result.OK.IsSuccess);
            Assert.True(Result.OK.IsOk);
            Assert.Equal(Result.SQLITE_OK, Result.OK.Code);

            // Test Row
            Assert.True(Result.Row.IsSuccess);
            Assert.True(Result.Row.IsRow);
            Assert.Equal(Result.SQLITE_ROW, Result.Row.Code);

            // Test Done
            Assert.True(Result.Done.IsSuccess);
            Assert.True(Result.Done.IsDone);
            Assert.Equal(Result.SQLITE_DONE, Result.Done.Code);

            // Test Error
            Assert.False(Result.Error.IsSuccess);
            Assert.True(Result.Error.IsError);
            Assert.Equal(Result.SQLITE_ERROR, Result.Error.Code);
        }

        [Fact]
        public void Result_ImplicitConversion_WorksCorrectly()
        {
            // Arrange
            int resultCode = Result.SQLITE_CONSTRAINT;

            // Act
            Result result = resultCode;

            // Assert
            Assert.Equal(resultCode, result.Code);
            Assert.False(result.IsSuccess);
            Assert.True(result.IsError);

            // Test conversion back to int
            int convertedCode = result;
            Assert.Equal(resultCode, convertedCode);
        }

        [Fact]
        public void Result_FactoryMethods_ReturnCorrectResults()
        {
            // Test success factory
            var success = Result.Success();
            Assert.Equal(Result.SQLITE_OK, success.Code);

            // Test row factory
            var row = Result.RowReady();
            Assert.Equal(Result.SQLITE_ROW, row.Code);

            // Test done factory
            var done = Result.ExecutionDone();
            Assert.Equal(Result.SQLITE_DONE, done.Code);

            // Test constraint violation
            var constraint = Result.ConstraintViolation();
            Assert.Equal(Result.SQLITE_CONSTRAINT, constraint.Code);

            // Test busy
            var busy = Result.DatabaseBusy();
            Assert.Equal(Result.SQLITE_BUSY, busy.Code);
        }

        [Fact]
        public void Result_ExtendedErrorCodes_WorkCorrectly()
        {
            // Arrange
            int constraintType = 5; // SQLITE_CONSTRAINT_PRIMARYKEY

            // Act
            var result = Result.ConstraintViolation(constraintType);

            // Assert
            Assert.True(result.HasExtendedCode());
            Assert.Equal(Result.SQLITE_CONSTRAINT, result.GetBaseCode());
            Assert.Equal(constraintType, result.GetExtendedCode());
            Assert.Equal(Result.SQLITE_CONSTRAINT | (constraintType << 8), result.Code);
        }

        [Fact]
        public void Result_ToString_ReturnsCorrectFormat()
        {
            // Arrange
            var result = Result.ConstraintViolation();

            // Act
            var resultString = result.ToString();
            var shortString = result.ToShortString();

            // Assert
            Assert.Contains("19", resultString); // SQLITE_CONSTRAINT = 19
            Assert.Contains("Abort due to constraint violation", resultString);
            Assert.Equal("CONSTRAINT", shortString);
        }

        [Fact]
        public void Result_CategoryDetection_WorksCorrectly()
        {
            // Test Success category
            Assert.Equal(ResultCategory.Success, Result.OK.GetCategory());

            // Test Row category
            Assert.Equal(ResultCategory.Row, Result.Row.GetCategory());

            // Test Done category
            Assert.Equal(ResultCategory.Done, Result.Done.GetCategory());

            // Test Error category
            Assert.Equal(ResultCategory.Error, Result.Error.GetCategory());
            Assert.Equal(ResultCategory.Error, Result.ConstraintViolation().GetCategory());
        }

        [Fact]
        public void Result_EqualityOperations_WorkCorrectly()
        {
            // Arrange
            var result1 = Result.ConstraintViolation();
            var result2 = Result.ConstraintViolation();
            var result3 = Result.DatabaseBusy();

            // Assert
            Assert.True(result1 == result2);
            Assert.False(result1 == result3);
            Assert.True(result1 != result3);
            Assert.True(result1.Equals(result2));
            Assert.False(result1.Equals(result3));
        }

        [Fact]
        public void Result_Extensions_WorkCorrectly()
        {
            // Test success case
            var success = Result.OK;
            Assert.True(success.ToBoolean());
            success.ThrowIfError(); // Should not throw
            success.ThrowIfNotSuccess(); // Should not throw

            // Test error case
            var error = Result.ConstraintViolation();
            Assert.False(error.ToBoolean());

            // Test exception throwing
            Assert.Throws<InvalidOperationException>(() => error.ThrowIfError());
            Assert.Throws<InvalidOperationException>(() => error.ThrowIfNotSuccess());

            // Test FromBoolean
            Assert.Equal(Result.OK, Result.FromBoolean(true));
            Assert.Equal(Result.Error, Result.FromBoolean(false));
        }

        [Theory]
        [InlineData(Result.SQLITE_OK, "Successful result")]
        [InlineData(Result.SQLITE_ROW, "Another row is ready")]
        [InlineData(Result.SQLITE_DONE, "Execution finished")]
        [InlineData(Result.SQLITE_ERROR, "Generic error")]
        [InlineData(Result.SQLITE_CONSTRAINT, "Abort due to constraint violation")]
        public void Result_GetDescription_ReturnsCorrectValues(int code, string expectedDescription)
        {
            // Arrange
            var result = new Result(code);

            // Act
            var description = result.Description;

            // Assert
            Assert.Equal(expectedDescription, description);
        }

        [Fact]
        public void Result_WithExtendedCode_ModifiesCorrectly()
        {
            // Arrange
            var original = Result.ConstraintViolation();

            // Act
            var modified = original.WithExtendedCode(3);

            // Assert
            Assert.Equal(Result.SQLITE_CONSTRAINT, modified.GetBaseCode());
            Assert.Equal(3, modified.GetExtendedCode());
            Assert.True(modified.HasExtendedCode());
        }
    }
}