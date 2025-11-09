using System;
using System.Linq;
using SharpQLite.Vdbe;
using Xunit;

namespace SharpQLite.Vdbe.Tests
{
    /// <summary>
    /// Comprehensive tests for AggregationEngine functionality
    /// </summary>
    public class AggregationEngineTests : IDisposable
    {
        private AggregationEngine _engine;

        public AggregationEngineTests()
        {
            _engine = new AggregationEngine();
        }

        public void Dispose()
        {
            _engine?.Dispose();
        }

        [Fact]
        public void AggregationEngine_CanBeCreated()
        {
            // Arrange & Act
            var engine = new AggregationEngine();

            // Assert
            Assert.NotNull(engine);
            Assert.Equal(0, engine.ActiveContexts);
            Assert.NotNull(engine.GetRegisteredFunctions());
        }

        [Fact]
        public void AggregationEngine_CreateContext_CreatesContextCorrectly()
        {
            // Arrange & Act
            var contextId = _engine.CreateContext();

            // Assert
            Assert.Equal(0, contextId);
            Assert.Equal(1, _engine.ActiveContexts);

            var context = _engine.GetContext(contextId);
            Assert.NotNull(context);
            Assert.Equal(contextId, context.ContextId);
        }

        [Fact]
        public void AggregationEngine_CreateMultipleContexts_IncrementsIds()
        {
            // Arrange & Act
            var context1 = _engine.CreateContext();
            var context2 = _engine.CreateContext();
            var context3 = _engine.CreateContext();

            // Assert
            Assert.Equal(0, context1);
            Assert.Equal(1, context2);
            Assert.Equal(2, context3);
            Assert.Equal(3, _engine.ActiveContexts);
        }

        [Fact]
        public void AggregationEngine_RemoveContext_RemovesCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();

            // Act
            var removed = _engine.RemoveContext(contextId);

            // Assert
            Assert.True(removed);
            Assert.Equal(0, _engine.ActiveContexts);
            Assert.Null(_engine.GetContext(contextId));
        }

        [Fact]
        public void AggregationEngine_RemoveNonExistentContext_ReturnsFalse()
        {
            // Arrange & Act
            var removed = _engine.RemoveContext(999);

            // Assert
            Assert.False(removed);
        }

        [Fact]
        public void AggregationEngine_CountFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetInt64(1) };
            var args2 = new[] { new MemoryCell().SetInt64(2) };
            var args3 = new[] { new MemoryCell() }; // NULL

            // Act
            _engine.StepAggregate(contextId, "count", args1);
            _engine.StepAggregate(contextId, "count", args2);
            _engine.StepAggregate(contextId, "count", args3);

            // Assert
            var context = _engine.GetContext(contextId);
            Assert.Equal(3, context.RowCount);
        }

        [Fact]
        public void AggregationEngine_SumFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetDouble(10.5) };
            var args2 = new[] { new MemoryCell().SetDouble(20.3) };
            var args3 = new[] { new MemoryCell() }; // NULL

            // Act
            _engine.StepAggregate(contextId, "sum", args1);
            _engine.StepAggregate(contextId, "sum", args2);
            _engine.StepAggregate(contextId, "sum", args3);

            var result = _engine.FinalizeAggregate(contextId, "sum", out var sumResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(30.8, sumResult.AsDouble());
        }

        [Fact]
        public void AggregationEngine_AvgFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetDouble(10.0) };
            var args2 = new[] { new MemoryCell().SetDouble(20.0) };
            var args3 = new[] { new MemoryCell().SetDouble(30.0) };

            // Act
            _engine.StepAggregate(contextId, "avg", args1);
            _engine.StepAggregate(contextId, "avg", args2);
            _engine.StepAggregate(contextId, "avg", args3);

            var result = _engine.FinalizeAggregate(contextId, "avg", out var avgResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(20.0, avgResult.AsDouble());
        }

        [Fact]
        public void AggregationEngine_MinFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetDouble(10.5) };
            var args2 = new[] { new MemoryCell().SetDouble(5.2) };
            var args3 = new[] { new MemoryCell().SetDouble(15.8) };

            // Act
            _engine.StepAggregate(contextId, "min", args1);
            _engine.StepAggregate(contextId, "min", args2);
            _engine.StepAggregate(contextId, "min", args3);

            var result = _engine.FinalizeAggregate(contextId, "min", out var minResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(5.2, minResult.AsDouble());
        }

        [Fact]
        public void AggregationEngine_MaxFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetDouble(10.5) };
            var args2 = new[] { new MemoryCell().SetDouble(5.2) };
            var args3 = new[] { new MemoryCell().SetDouble(15.8) };

            // Act
            _engine.StepAggregate(contextId, "max", args1);
            _engine.StepAggregate(contextId, "max", args2);
            _engine.StepAggregate(contextId, "max", args3);

            var result = _engine.FinalizeAggregate(contextId, "max", out var maxResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(15.8, maxResult.AsDouble());
        }

        [Fact]
        public void AggregationEngine_GroupConcatFunction_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var args1 = new[] { new MemoryCell().SetString("apple") };
            var args2 = new[] { new MemoryCell().SetString("banana") };
            var args3 = new[] { new MemoryCell().SetString("cherry") };

            // Act
            _engine.StepAggregate(contextId, "group_concat", args1);
            _engine.StepAggregate(contextId, "group_concat", args2);
            _engine.StepAggregate(contextId, "group_concat", args3);

            var result = _engine.FinalizeAggregate(contextId, "group_concat", out var concatResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal("apple,banana,cherry", concatResult.AsString());
        }

        [Fact]
        public void AggregationEngine_MultipleAggregates_WorksCorrectly()
        {
            // Arrange
            var contextId = _engine.CreateContext();
            var valueArgs = new[] { new MemoryCell().SetDouble(10.0) };

            // Act
            _engine.StepAggregate(contextId, "count", valueArgs);
            _engine.StepAggregate(contextId, "sum", valueArgs);
            _engine.StepAggregate(contextId, "avg", valueArgs);
            _engine.StepAggregate(contextId, "min", valueArgs);
            _engine.StepAggregate(contextId, "max", valueArgs);

            var countResult = _engine.FinalizeAggregate(contextId, "count", out var count);
            var sumResult = _engine.FinalizeAggregate(contextId, "sum", out var sum);
            var avgResult = _engine.FinalizeAggregate(contextId, "avg", out var avg);
            var minResult = _engine.FinalizeAggregate(contextId, "min", out var min);
            var maxResult = _engine.FinalizeAggregate(contextId, "max", out var max);

            // Assert
            Assert.Equal(Result.OK, countResult);
            Assert.Equal(Result.OK, sumResult);
            Assert.Equal(Result.OK, avgResult);
            Assert.Equal(Result.OK, minResult);
            Assert.Equal(Result.OK, maxResult);

            Assert.Equal(1, count.AsInt64());
            Assert.Equal(10.0, sum.AsDouble());
            Assert.Equal(10.0, avg.AsDouble());
            Assert.Equal(10.0, min.AsDouble());
            Assert.Equal(10.0, max.AsDouble());
        }

        [Fact]
        public void AggregationEngine_FinalizeWithoutStep_ReturnsDefaultValue()
        {
            // Arrange
            var contextId = _engine.CreateContext();

            // Act
            var result = _engine.FinalizeAggregate(contextId, "count", out var countResult);
            var sumResult = _engine.FinalizeAggregate(contextId, "sum", out var sumResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(Result.OK, sumResult);
            Assert.Equal(0, countResult.AsInt64());
            Assert.True(sumResult.IsNull);
        }

        [Fact]
        public void AggregationEngine_ResetAll_ResetsAllContexts()
        {
            // Arrange
            var context1 = _engine.CreateContext();
            var context2 = _engine.CreateContext();
            _engine.StepAggregate(context1, "count", new[] { new MemoryCell().SetInt64(1) });
            _engine.StepAggregate(context2, "count", new[] { new MemoryCell().SetInt64(1) });

            // Act
            _engine.ResetAll();

            // Assert
            var ctx1 = _engine.GetContext(context1);
            var ctx2 = _engine.GetContext(context2);
            Assert.Equal(0, ctx1.RowCount);
            Assert.Equal(0, ctx2.RowCount);
        }

        [Fact]
        public void AggregationEngine_ClearAll_RemovesAllContexts()
        {
            // Arrange
            _engine.CreateContext();
            _engine.CreateContext();

            // Act
            _engine.ClearAll();

            // Assert
            Assert.Equal(0, _engine.ActiveContexts);
        }

        [Fact]
        public void AggregationEngine_GetRegisteredFunctions_ReturnsBuiltInFunctions()
        {
            // Arrange & Act
            var functions = _engine.GetRegisteredFunctions();

            // Assert
            Assert.NotEmpty(functions);
            Assert.Contains("count", functions);
            Assert.Contains("sum", functions);
            Assert.Contains("avg", functions);
            Assert.Contains("min", functions);
            Assert.Contains("max", functions);
            Assert.Contains("group_concat", functions);
        }

        [Fact]
        public void AggregationEngine_RegisterCustomFunction_WorksCorrectly()
        {
            // Arrange
            var customFunction = new TestAggregateFunction();

            // Act
            _engine.RegisterFunction("custom", customFunction);

            // Assert
            var functions = _engine.GetRegisteredFunctions();
            Assert.Contains("custom", functions);
        }

        [Fact]
        public void AggregationEngine_GetMemoryStats_ReturnsStats()
        {
            // Arrange & Act
            var stats = _engine.GetMemoryStats();

            // Assert
            Assert.NotNull(stats);
            Assert.True(stats.TotalAllocated >= 0);
        }

        [Fact]
        public void AggregationEngine_Dispose_CleansUpResources()
        {
            // Arrange
            var engine = new AggregationEngine();
            engine.CreateContext();

            // Act & Assert - Should not throw
            engine.Dispose();
        }

        // Helper test aggregate function
        private sealed class TestAggregateFunction : AggregateFunction
        {
            public TestAggregateFunction() : base("custom", 1) { }

            public override AggregateState CreateState(MemoryManager memoryManager)
            {
                return new TestAggregateState(memoryManager);
            }

            public override Result Step(AggregateState state, ReadOnlySpan<MemoryCell> args)
            {
                return ((TestAggregateState)state).Step(args);
            }

            public override Result Finalize(AggregateState state, out MemoryCell result)
            {
                return ((TestAggregateState)state).Finalize(out result);
            }

            public override MemoryCell GetDefaultValue()
            {
                var cell = new MemoryCell();
                cell.SetInt64(0);
                return cell;
            }
        }

        private sealed class TestAggregateState : AggregateState
        {
            private long _sum;

            public TestAggregateState(MemoryManager memoryManager) : base(memoryManager)
            {
                _sum = 0;
            }

            public Result Step(ReadOnlySpan<MemoryCell> args)
            {
                if (args.Length > 0 && !args[0].IsNull)
                {
                    _sum += args[0].AsInt64();
                }
                return Result.OK;
            }

            public Result Finalize(out MemoryCell result)
            {
                result = new MemoryCell();
                result.SetInt64(_sum);
                return Result.OK;
            }

            public override void Reset() => _sum = 0;
            public override void Dispose() { }
        }
    }
}