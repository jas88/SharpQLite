using System;
using System.Linq;
using System.Threading.Tasks;
using SharpQLite.Vdbe;
using Xunit;

namespace SharpQLite.Vdbe.Tests
{
    /// <summary>
    /// Comprehensive tests for VdbeProgram functionality
    /// </summary>
    public class VdbeProgramTests : IDisposable
    {
        private VdbeProgram _program;

        public VdbeProgramTests()
        {
            _program = new VdbeProgram();
        }

        public void Dispose()
        {
            _program?.Dispose();
        }

        [Fact]
        public void VdbeProgram_CanBeCreated()
        {
            // Arrange & Act
            var program = new VdbeProgram();

            // Assert
            Assert.NotNull(program);
            Assert.Equal(0, program.Operations.Count);
            Assert.Equal(ExecutionState.Created, program.State);
            Assert.False(program.IsRunning);
            Assert.False(program.IsHalted);
        }

        [Fact]
        public void VdbeProgram_AddOperation_AddsOperationCorrectly()
        {
            // Arrange
            var operation = VdbeOp.Integer(42, 1);

            // Act
            var address = _program.AddOperation(operation);

            // Assert
            Assert.Equal(0, address);
            Assert.Single(_program.Operations);
            Assert.Equal(operation.Opcode, _program.Operations[0].Opcode);
        }

        [Fact]
        public void VdbeProgram_AddOperations_AddsMultipleOperations()
        {
            // Arrange
            var operations = new[]
            {
                VdbeOp.Integer(1, 1),
                VdbeOp.Integer(2, 2),
                VdbeOp.Integer(3, 3)
            };

            // Act
            var address = _program.AddOperations(operations);

            // Assert
            Assert.Equal(0, address);
            Assert.Equal(3, _program.Operations.Count);
        }

        [Fact]
        public void VdbeProgram_InsertOperation_InsertsAtCorrectAddress()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(3, 3));

            // Act
            _program.InsertOperation(1, VdbeOp.Integer(2, 2));

            // Assert
            Assert.Equal(3, _program.Operations.Count);
            Assert.Equal(OpCode.Integer, _program.Operations[0].Opcode);
            Assert.Equal(OpCode.Integer, _program.Operations[1].Opcode);
            Assert.Equal(OpCode.Integer, _program.Operations[2].Opcode);
            Assert.Equal(1, _program.Operations[1].P1);
        }

        [Fact]
        public void VdbeProgram_ReplaceOperation_ReplacesCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));

            // Act
            _program.ReplaceOperation(0, VdbeOp.Integer(2, 2));

            // Assert
            Assert.Single(_program.Operations);
            Assert.Equal(2, _program.Operations[0].P1);
        }

        [Fact]
        public void VdbeProgram_RemoveOperation_RemovesCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));

            // Act
            _program.RemoveOperation(0);

            // Assert
            Assert.Single(_program.Operations);
            Assert.Equal(2, _program.Operations[0].P1);
        }

        [Fact]
        public void VdbeProgram_Reset_ResetsStateCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));

            // Act
            _program.Reset();

            // Assert
            Assert.Equal(ExecutionState.Ready, _program.State);
            Assert.Equal(0, _program.ProgramCounter);
        }

        [Fact]
        public async Task VdbeProgram_ExecuteAsync_ExecutesSimpleProgram()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(42, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = await _program.ExecuteAsync();

            // Assert
            Assert.True(result.IsSuccess);
            Assert.Equal(ExecutionState.Completed, _program.State);
            Assert.Equal(2, _program.TotalSteps);
        }

        [Fact]
        public async Task VdbeProgram_StepAsync_ExecutesStepByStep()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(42, 1));
            _program.AddOperation(VdbeOp.Integer(24, 2));
            _program.AddOperation(VdbeOp.Halt());

            // Act & Assert
            var step1 = await _program.StepAsync();
            Assert.Equal(ExecutionStepResult.Continue, step1);
            Assert.Equal(1, _program.TotalSteps);

            var step2 = await _program.StepAsync();
            Assert.Equal(ExecutionStepResult.Continue, step2);
            Assert.Equal(2, _program.TotalSteps);

            var step3 = await _program.StepAsync();
            Assert.Equal(ExecutionStepResult.Halted, step3);
            Assert.Equal(3, _program.TotalSteps);
        }

        [Fact]
        public void VdbeProgram_AddBreakpoint_AddsCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));

            // Act
            var breakpoint = _program.AddBreakpoint(1);

            // Assert
            Assert.NotNull(breakpoint);
            Assert.Equal(1, breakpoint.Address);
            Assert.Single(_program.GetBreakpoints());
        }

        [Fact]
        public void VdbeProgram_AddOpcodeBreakpoint_AddsCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Add(1, 2, 3));

            // Act
            var breakpoint = _program.AddOpcodeBreakpoint(OpCode.Add);

            // Assert
            Assert.NotNull(breakpoint);
            Assert.Equal(OpCode.Add, breakpoint.TargetOpcode);
            Assert.Single(_program.GetBreakpoints());
        }

        [Fact]
        public void VdbeProgram_RemoveBreakpoint_RemovesCorrectly()
        {
            // Arrange
            var breakpoint = _program.AddBreakpoint(0);

            // Act
            var removed = _program.RemoveBreakpoint(breakpoint);

            // Assert
            Assert.True(removed);
            Assert.Empty(_program.GetBreakpoints());
        }

        [Fact]
        public void VdbeProgram_ClearBreakpoints_RemovesAll()
        {
            // Arrange
            _program.AddBreakpoint(0);
            _program.AddBreakpoint(1);

            // Act
            _program.ClearBreakpoints();

            // Assert
            Assert.Empty(_program.GetBreakpoints());
        }

        [Fact]
        public void VdbeProgram_Pause_PausesExecution()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));

            // Act
            _program.Pause();

            // Assert
            Assert.True(_program.IsPaused);
            Assert.Equal(ExecutionState.Paused, _program.State);
        }

        [Fact]
        public void VdbeProgram_Resume_ResumesExecution()
        {
            // Arrange
            _program.Pause();

            // Act
            _program.Resume();

            // Assert
            Assert.False(_program.IsPaused);
            Assert.Equal(ExecutionState.Running, _program.State);
        }

        [Fact]
        public void VdbeProgram_Halt_HaltsExecution()
        {
            // Act
            _program.Halt("Test halt");

            // Assert
            Assert.True(_program.IsHalted);
            Assert.Equal(ExecutionState.Halted, _program.State);
        }

        [Fact]
        public void VdbeProgram_GetStatistics_ReturnsCorrectStats()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));

            // Act
            var stats = _program.GetStatistics();

            // Assert
            Assert.Equal(2, stats.ProgramSize);
            Assert.Equal(0, stats.ProgramCounter);
            Assert.Equal(ExecutionState.Ready, stats.State);
        }

        [Fact]
        public void VdbeProgram_Optimize_OptimizesProgram()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Goto(2));
            _program.AddOperation(VdbeOp.Goto(1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = _program.Optimize();

            // Assert
            Assert.True(result.IsOptimized);
            Assert.True(result.ReductionRatio > 0);
        }

        [Fact]
        public void VdbeProgram_Validate_ValidatesCorrectProgram()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = _program.Validate();

            // Assert
            Assert.True(result.IsValid);
        }

        [Fact]
        public void VdbeProgram_Validate_DetectsInvalidJump()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Goto(10)); // Invalid jump target
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var result = _program.Validate();

            // Assert
            Assert.False(result.IsValid);
            Assert.NotEmpty(result.Errors);
        }

        [Fact]
        public void VdbeProgram_ExportProgram_ExportsCorrectly()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(42, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var exported = _program.ExportProgram();

            // Assert
            Assert.Contains("Integer", exported);
            Assert.Contains("Halt", exported);
            Assert.Contains("2 operations", exported);
        }

        [Fact]
        public async Task VdbeProgram_DebugAsync_ExecutesWithDebugging()
        {
            // Arrange
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Integer(2, 2));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var steps = new List<VdbeStepResult>();
            await foreach (var step in _program.DebugAsync())
            {
                steps.Add(step);
            }

            // Assert
            Assert.Equal(3, steps.Count);
            Assert.All(steps, step => step.State == ExecutionState.Running || step.State == ExecutionState.Halted);
        }

        [Fact]
        public void VdbeProgram_EnableTracing_ControlsTracing()
        {
            // Arrange & Act
            _program.EnableTracing = true;

            // Assert
            Assert.True(_program.EnableTracing);
        }

        [Fact]
        public void VdbeProgram_EnableProfiling_ControlsProfiling()
        {
            // Arrange & Act
            _program.EnableProfiling = true;

            // Assert
            Assert.True(_program.EnableProfiling);
        }

        [Fact]
        public void VdbeProgram_Dispose_CleansUpResources()
        {
            // Arrange
            var program = new VdbeProgram();
            program.AddOperation(VdbeOp.Integer(1, 1));

            // Act & Assert - Should not throw
            program.Dispose();
        }

        [Fact]
        public void VdbeProgram_EventRaised_WhenStepCompleted()
        {
            // Arrange
            var eventRaised = false;
            _program.StepCompleted += (sender, args) => eventRaised = true;
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var task = _program.ExecuteAsync();
            task.Wait();

            // Assert
            Assert.True(eventRaised);
        }

        [Fact]
        public void VdbeProgram_EventRaised_WhenBreakpointHit()
        {
            // Arrange
            var eventRaised = false;
            _program.BreakpointHit += (sender, args) => eventRaised = true;
            _program.AddOperation(VdbeOp.Integer(1, 1));
            _program.AddBreakpoint(0);
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var task = _program.DebugAsync().ToListAsync();
            task.Wait();

            // Assert
            Assert.True(eventRaised);
        }

        [Fact]
        public void VdbeProgram_EventRaised_WhenErrorOccurred()
        {
            // Arrange
            var eventRaised = false;
            _program.ErrorOccurred += (sender, args) => eventRaised = true;
            _program.AddOperation(VdbeOp.Simple(OpCode.Divide, 1, 2, 3)); // Will cause division by zero

            // Act
            var task = _program.ExecuteAsync();
            try
            {
                task.Wait();
            }
            catch
            {
                // Expected to fail
            }

            // Assert
            Assert.True(eventRaised);
        }

        [Fact]
        public void VdbeProgram_EventRaised_WhenExecutionHalted()
        {
            // Arrange
            var eventRaised = false;
            _program.ExecutionHalted += (sender, args) => eventRaised = true;
            _program.AddOperation(VdbeOp.Halt());

            // Act
            var task = _program.ExecuteAsync();
            task.Wait();

            // Assert
            Assert.True(eventRaised);
        }
    }
}