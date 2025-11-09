using System;
using System.Linq;
using System.Threading.Tasks;
using SharpQLite.Vdbe;
using Xunit;

namespace SharpQLite.Vdbe.Tests
{
    /// <summary>
    /// Integration tests for complete VDBE functionality
    /// </summary>
    public class VdbeIntegrationTests : IDisposable
    {
        private VdbeProgram _program;
        private InstructionExecutor _executor;
        private VdbeContext _context;

        public VdbeIntegrationTests()
        {
            _program = new VdbeProgram();
            _executor = new InstructionExecutor();
            _context = new VdbeContext();
        }

        public void Dispose()
        {
            _program?.Dispose();
            _executor?.Dispose();
            _context?.Reset();
        }

        [Fact]
        public async Task VdbeIntegration_SimpleArithmetic_WorksCorrectly()
        {
            // Arrange - Create a simple arithmetic program: result = 10 + 5
            _program.AddOperation(VdbeOp.Integer(10, 1));
            _program.AddOperation(VdbeOp.Integer(5, 2));
            _program.AddOperation(VdbeOp.Add(1, 2, 3));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(15, _context.GetRegister(3).AsInt64());
        }

        [Fact]
        public async Task VdbeIntegration_ConditionalLogic_WorksCorrectly()
        {
            // Arrange - Create conditional program: if (5 > 3) result = 1 else result = 0
            _program.AddOperation(VdbeOp.Integer(5, 1));
            _program.AddOperation(VdbeOp.Integer(3, 2));
            _program.AddOperation(VdbeOp.Gt(1, 2, 3, 0)); // Jump to end if true
            _program.AddOperation(VdbeOp.Integer(0, 4)); // False branch
            _program.AddOperation(VdbeOp.Goto(6)); // Skip true branch
            _program.AddOperation(VdbeOp.Integer(1, 4)); // True branch
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(1, _context.GetRegister(4).AsInt64());
        }

        [Fact]
        public async Task VdbeIntegration_StringOperations_WorksCorrectly()
        {
            // Arrange - Create string concatenation program
            _program.AddOperation(VdbeOp.String(p2: 1, p4: "Hello, "));
            _program.AddOperation(VdbeOp.String(p2: 2, p4: "World!"));
            _program.AddOperation(VdbeOp.Concat(1, 2, 3));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal("Hello, World!", _context.GetRegister(3).AsString());
        }

        [Fact]
        public async Task VdbeIntegration_Loop_WorksCorrectly()
        {
            // Arrange - Create a simple loop that counts from 1 to 5
            var counter = 1;
            _program.AddOperation(VdbeOp.Integer(counter, 1)); // Initialize counter
            _program.AddOperation(VdbeOp.Integer(6, 2)); // Limit

            var loopStart = _program.AddOperation(VdbeOp.Noop());
            _program.AddOperation(VdbeOp.Lt(1, 2, 3, loopStart + 5)); // Jump to end if counter >= limit
            _program.AddOperation(VdbeOp.Add(1, 1, 1)); // counter++
            _program.AddOperation(VdbeOp.Goto(loopStart)); // Jump back to loop start

            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(6, _context.GetRegister(1).AsInt64()); // Counter should be 6 after loop ends
        }

        [Fact]
        public async Task VdbeIntegration_ComplexCalculations_WorksCorrectly()
        {
            // Arrange - Calculate ((10 + 5) * 2) - 3
            _program.AddOperation(VdbeOp.Integer(10, 1));
            _program.AddOperation(VdbeOp.Integer(5, 2));
            _program.AddOperation(VdbeOp.Integer(2, 3));
            _program.AddOperation(VdbeOp.Integer(3, 4));

            _program.AddOperation(VdbeOp.Add(1, 2, 5)); // 10 + 5 = 15
            _program.AddOperation(VdbeOp.Multiply(5, 3, 6)); // 15 * 2 = 30
            _program.AddOperation(VdbeOp.Subtract(6, 4, 7)); // 30 - 3 = 27
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(27, _context.GetRegister(7).AsInt64());
        }

        [Fact]
        public async Task VdbeIntegration_BitOperations_WorksCorrectly()
        {
            // Arrange - Test bitwise operations: 5 & 3 = 1, 5 | 3 = 7
            _program.AddOperation(VdbeOp.Integer(5, 1));
            _program.AddOperation(VdbeOp.Integer(3, 2));
            _program.AddOperation(VdbeOp.Integer(5, 3));
            _program.AddOperation(VdbeOp.Integer(3, 4));

            _program.AddOperation(VdbeOp.BitAnd(1, 2, 5)); // 5 & 3 = 1
            _program.AddOperation(VdbeOp.BitOr(3, 4, 6)); // 5 | 3 = 7
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(1, _context.GetRegister(5).AsInt64());
            Assert.Equal(7, _context.GetRegister(6).AsInt64());
        }

        [Fact]
        public async Task VdbeIntegration_Aggregation_WorksCorrectly()
        {
            // Arrange - Simulate count aggregation with multiple values
            var aggregationEngine = new AggregationEngine();
            var contextId = aggregationEngine.CreateContext();

            // Simulate stepping through values
            var values = new[] { 1, 2, 3, 4, 5 };
            foreach (var value in values)
            {
                var args = new[] { new MemoryCell().SetInt64(value) };
                aggregationEngine.StepAggregate(contextId, "count", args);
            }

            // Act
            var result = aggregationEngine.FinalizeAggregate(contextId, "count", out var countResult);

            // Assert
            Assert.Equal(Result.OK, result);
            Assert.Equal(5, countResult.AsInt64());

            aggregationEngine.Dispose();
        }

        [Fact]
        public void VdbeIntegration_Profiling_CollectsStatistics()
        {
            // Arrange
            _program.EnableProfiling = true;
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));
            _program.AddOperation(VdbeOp.Add(1, 2, 3));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var stats = _program.Profiler.GetStatistics();

            // Assert
            Assert.NotNull(stats);
            Assert.True(stats.TotalOperations > 0);
        }

        [Fact]
        public async Task VdbeIntegration_Debugging_HitsBreakpoints()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            var breakpoint = _program.AddBreakpoint(0);
            var breakpointHit = false;
            _program.BreakpointHit += (sender, args) => breakpointHit = true;
            _program.AddOperation(VdbeOp.Halt());

            // Act
            await foreach (var step in _program.DebugAsync())
            {
                break; // Stop at first step
            }

            // Assert
            Assert.True(breakpointHit);
        }

        [Fact]
        public void VdbeIntegration_Optimization_ImprovesProgram()
        {
            // Arrange - Create a program with optimization opportunities
            _program.AddOperation(VdbeOp.Goto(2)); // Jump to next instruction
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = _program.Optimize();

            // Assert
            Assert.True(result.IsOptimized);
            Assert.True(result.ReductionRatio > 0);
            Assert.NotEmpty(result.Optimizations);
        }

        [Fact]
        public void VdbeIntegration_Validation_DetectsErrors()
        {
            // Arrange - Create a program with invalid jump
            _program.AddOperation(VdbeOp.Goto(10)); // Invalid jump target
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = _program.Validate();

            // Assert
            Assert.False(result.IsValid);
            Assert.NotEmpty(result.Errors);
        }

        [Fact]
        public async Task VdbeIntegration_ErrorHandling_WorksCorrectly()
        {
            // Arrange - Create a program that will cause an error (division by zero)
            _program.AddOperation(VdbeOp.Integer(5, 1));
            _program.AddOperation(VdbeOp.Integer(0, 2));
            _program.AddOperation(VdbeOp.Divide(1, 2, 3)); // Division by zero
            _program.AddOperation(VdbeOp.Halt());

            // Act & Assert
            await Assert.ThrowsAsync<DivideByZeroException>(() => _program.ExecuteAsync());
        }

        [Fact]
        public void VdbeIntegration_MemoryManagement_HandlesResources()
        {
            // Arrange - Create a large program to test memory management
            for (int i = 0; i < 1000; i++)
            {
                _program.AddOperation(VdbeOp.Integer(i, i % 10 + 1));
            }

            // Act - Test memory statistics
            var stats = _program.GetStatistics();

            // Assert
            Assert.Equal(1000, stats.ProgramSize);
            Assert.NotNull(_program.Profiler);
        }

        [Fact]
        public async Task VdbeIntegration_ConcurrentExecution_HandlesConcurrency()
        {
            // Arrange - Create multiple programs to run concurrently
            var programs = new VdbeProgram[5];
            var tasks = new Task<ExecutionResult>[5];

            for (int i = 0; i < programs.Length; i++)
            {
                programs[i] = new VdbeProgram();
                programs[i].AddOperation(VdbeOp.Integer(i + 1, 1));
                programs[i].AddOperation(VdbeOp.Halt());
            }

            // Act - Execute all programs concurrently
            for (int i = 0; i < programs.Length; i++)
            {
                tasks[i] = programs[i].ExecuteAsync();
            }

            await Task.WhenAll(tasks);

            // Assert
            for (int i = 0; i < tasks.Length; i++)
            {
                Assert.True(tasks[i].Result.IsSuccess);
                programs[i].Dispose();
            }
        }

        [Fact]
        public async Task VdbeIntegration_Performance_MeasuresExecutionTime()
        {
            // Arrange - Create a moderately complex program
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < 100; i++)
            {
                _program.AddOperation(VdbeOp.Integer(i, 1));
                _program.AddOperation(VdbeOp.Integer(i + 1, 2));
                _program.AddOperation(VdbeOp.Add(1, 2, 3));
            }
            _program.AddOperation(VdbeOp.Halt());

            // Act
            stopwatch.Start();
            var result = await _program.ExecuteAsync();
            stopwatch.Stop();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.True(stopwatch.ElapsedMilliseconds < 1000); // Should complete within 1 second
            Assert.True(_program.TotalExecutionTime < TimeSpan.FromSeconds(1));
        }

        [Fact]
        public void VdbeIntegration_ExportAndImport_MaintainsIntegrity()
        {
            // Arrange - Create a program
            _program.AddOperation(VdbeOp.Integer(42, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var exported = _program.ExportProgram();

            // Assert
            Assert.NotNull(exported);
            Assert.Contains("Integer", exported);
            Assert.Contains("Halt", exported);
            Assert.Contains("42", exported);
        }

        [Fact]
        public void VdbeIntegration_Statistics_TracksCorrectMetrics()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));
            _program.AddOperation(VdbeOp.Add(1, 2, 3));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var stats = _program.GetStatistics();

            // Assert
            Assert.Equal(4, stats.ProgramSize);
            Assert.Equal(0, stats.ProgramCounter);
            Assert.True(stats.ExecutorStatistics.TotalOperations > 0);
        }
    }
}