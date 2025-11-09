using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// Complete VDBE program execution engine with stepping, profiling, and debugging capabilities.
    /// High-performance implementation with comprehensive execution monitoring.
    /// </summary>
    public sealed class VdbeProgram : IDisposable
    {
        private readonly List<VdbeOp> _operations;
        private readonly InstructionExecutor _executor;
        private readonly VdbeContext _context;
        private readonly List<Breakpoint> _breakpoints;
        private readonly ExecutionProfiler _profiler;
        private readonly ReaderWriterLockSlim _executionLock;

        // Execution state
        private int _programCounter;
        private ExecutionState _state;
        private ExecutionMode _mode;
        private bool _isStepping;
        private bool _isRunning;
        private bool _isPaused;
        private bool _isHalted;
        private Exception? _lastException;
        private VdbeOp? _currentOperation;

        // Statistics and monitoring
        private readonly Stopwatch _executionTimer;
        private long _totalSteps;
        private long _totalOperations;
        private Dictionary<OpCode, long> _opcodeCounts;
        private Dictionary<OpCode, TimeSpan> _opcodeTimes;

        // Events
        public event EventHandler<VdbeStepEventArgs>? StepCompleted;
        public event EventHandler<VdbeBreakpointEventArgs>? BreakpointHit;
        public event EventHandler<VdbeErrorEventArgs>? ErrorOccurred;
        public event EventHandler<VdbeHaltedEventArgs>? ExecutionHalted;

        /// <summary>
        /// Gets the program operations
        /// </summary>
        public IReadOnlyList<VdbeOp> Operations => _operations.AsReadOnly();

        /// <summary>
        /// Gets the current program counter
        /// </summary>
        public int ProgramCounter => _programCounter;

        /// <summary>
        /// Gets the current execution state
        /// </summary>
        public ExecutionState State => _state;

        /// <summary>
        /// Gets the current execution mode
        /// </summary>
        public ExecutionMode Mode => _mode;

        /// <summary>
        /// Gets whether execution is currently running
        /// </summary>
        public bool IsRunning => _isRunning;

        /// <summary>
        /// Gets whether execution is paused
        /// </summary>
        public bool IsPaused => _isPaused;

        /// <summary>
        /// Gets whether execution has halted
        /// </summary>
        public bool IsHalted => _isHalted;

        /// <summary>
        /// Gets the current operation being executed
        /// </summary>
        public VdbeOp? CurrentOperation => _currentOperation;

        /// <summary>
        /// Gets the last exception that occurred
        /// </summary>
        public Exception? LastException => _lastException;

        /// <summary>
        /// Gets the execution context
        /// </summary>
        public VdbeContext Context => _context;

        /// <summary>
        /// Gets the execution profiler
        /// </summary>
        public ExecutionProfiler Profiler => _profiler;

        /// <summary>
        /// Gets the total number of steps executed
        /// </summary>
        public long TotalSteps => _totalSteps;

        /// <summary>
        /// Gets the total number of operations executed
        /// </summary>
        public long TotalOperations => _totalOperations;

        /// <summary>
        /// Gets the total execution time
        /// </summary>
        public TimeSpan TotalExecutionTime => _executionTimer.Elapsed;

        /// <summary>
        /// Gets or sets whether tracing is enabled
        /// </summary>
        public bool EnableTracing
        {
            get => _executor.EnableTracing;
            set => _executor.EnableTracing = value;
        }

        /// <summary>
        /// Gets or sets whether profiling is enabled
        /// </summary>
        public bool EnableProfiling
        {
            get => _executor.EnableProfiling;
            set => _executor.EnableProfiling = value;
        }

        /// <summary>
        /// Initializes a new VDBE program
        /// </summary>
        public VdbeProgram()
        {
            _operations = new List<VdbeOp>();
            _executor = new InstructionExecutor();
            _context = new VdbeContext();
            _breakpoints = new List<Breakpoint>();
            _profiler = new ExecutionProfiler();
            _executionLock = new ReaderWriterLockSlim();

            _programCounter = 0;
            _state = ExecutionState.Created;
            _mode = ExecutionMode.Normal;
            _isStepping = false;
            _isRunning = false;
            _isPaused = false;
            _isHalted = false;

            _executionTimer = new Stopwatch();
            _totalSteps = 0;
            _totalOperations = 0;
            _opcodeCounts = new Dictionary<OpCode, long>();
            _opcodeTimes = new Dictionary<OpCode, TimeSpan>();
        }

        /// <summary>
        /// Adds an operation to the program
        /// </summary>
        public int AddOperation(VdbeOp operation)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            _executionLock.EnterWriteLock();
            try
            {
                var address = _operations.Count;
                _operations.Add(operation);
                return address;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Adds multiple operations to the program
        /// </summary>
        public int AddOperations(IEnumerable<VdbeOp> operations)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            _executionLock.EnterWriteLock();
            try
            {
                var address = _operations.Count;
                _operations.AddRange(operations);
                return address;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Inserts an operation at a specific address
        /// </summary>
        public void InsertOperation(int address, VdbeOp operation)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            if (address < 0 || address > _operations.Count)
                throw new ArgumentOutOfRangeException(nameof(address));

            _executionLock.EnterWriteLock();
            try
            {
                _operations.Insert(address, operation);
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Replaces an operation at a specific address
        /// </summary>
        public void ReplaceOperation(int address, VdbeOp operation)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            if (address < 0 || address >= _operations.Count)
                throw new ArgumentOutOfRangeException(nameof(address));

            _executionLock.EnterWriteLock();
            try
            {
                _operations[address] = operation;
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Removes an operation at a specific address
        /// </summary>
        public void RemoveOperation(int address)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            if (address < 0 || address >= _operations.Count)
                throw new ArgumentOutOfRangeException(nameof(address));

            _executionLock.EnterWriteLock();
            try
            {
                _operations.RemoveAt(address);
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Resets the program for re-execution
        /// </summary>
        public void Reset()
        {
            ThrowIfDisposed();

            _executionLock.EnterWriteLock();
            try
            {
                _programCounter = 0;
                _state = ExecutionState.Ready;
                _isStepping = false;
                _isRunning = false;
                _isPaused = false;
                _isHalted = false;
                _lastException = null;
                _currentOperation = null;

                _executionTimer.Reset();
                _totalSteps = 0;
                _totalOperations = 0;

                _context.Reset();
                _profiler.Reset();
                _executor.ResetStatistics();
            }
            finally
            {
                _executionLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// Executes the program to completion
        /// </summary>
        public async Task<ExecutionResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            Reset();
            _mode = ExecutionMode.Normal;
            _isRunning = true;
            _state = ExecutionState.Running;
            _executionTimer.Start();

            try
            {
                while (!_isHalted && _programCounter < _operations.Count && !cancellationToken.IsCancellationRequested)
                {
                    var stepResult = await StepInternalAsync(cancellationToken);
                    if (stepResult != ExecutionStepResult.Continue)
                    {
                        break;
                    }
                }

                return CreateExecutionResult();
            }
            catch (Exception ex)
            {
                _lastException = ex;
                _state = ExecutionState.Error;
                ErrorOccurred?.Invoke(this, new VdbeErrorEventArgs(ex, _currentOperation, _programCounter));
                throw;
            }
            finally
            {
                _isRunning = false;
                _executionTimer.Stop();
                _state = _isHalted ? ExecutionState.Halted : ExecutionState.Completed;
            }
        }

        /// <summary>
        /// Executes a single step of the program
        /// </summary>
        public async Task<ExecutionStepResult> StepAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (!_isRunning && _state == ExecutionState.Created)
            {
                Reset();
                _mode = ExecutionMode.Stepping;
                _isRunning = true;
                _state = ExecutionState.Running;
                _executionTimer.Start();
            }

            return await StepInternalAsync(cancellationToken);
        }

        /// <summary>
        /// Executes the program with step-by-step debugging
        /// </summary>
        public async IAsyncEnumerable<VdbeStepResult> DebugAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            Reset();
            _mode = ExecutionMode.Debug;
            _isRunning = true;
            _state = ExecutionState.Running;
            _executionTimer.Start();

            try
            {
                while (!_isHalted && _programCounter < _operations.Count && !cancellationToken.IsCancellationRequested)
                {
                    var stepResult = await StepInternalAsync(cancellationToken);
                    yield return new VdbeStepResult
                    {
                        ProgramCounter = _programCounter,
                        Operation = _currentOperation,
                        Result = stepResult,
                        Context = _context,
                        State = _state
                    };

                    if (stepResult != ExecutionStepResult.Continue)
                    {
                        break;
                    }
                }
            }
            finally
            {
                _isRunning = false;
                _executionTimer.Stop();
                _state = _isHalted ? ExecutionState.Halted : ExecutionState.Completed;
            }
        }

        /// <summary>
        /// Adds a breakpoint at a specific address
        /// </summary>
        public Breakpoint AddBreakpoint(int address, BreakpointType type = BreakpointType.Address, string? condition = null)
        {
            ThrowIfDisposed();

            if (address < 0 || address >= _operations.Count)
                throw new ArgumentOutOfRangeException(nameof(address));

            var breakpoint = new Breakpoint(address, type, condition);
            _breakpoints.Add(breakpoint);
            return breakpoint;
        }

        /// <summary>
        /// Adds a breakpoint on a specific opcode
        /// </summary>
        public Breakpoint AddOpcodeBreakpoint(OpCode opcode, string? condition = null)
        {
            ThrowIfDisposed();

            var breakpoint = new Breakpoint(-1, BreakpointType.Opcode, condition) { TargetOpcode = opcode };
            _breakpoints.Add(breakpoint);
            return breakpoint;
        }

        /// <summary>
        /// Removes a breakpoint
        /// </summary>
        public bool RemoveBreakpoint(Breakpoint breakpoint)
        {
            ThrowIfDisposed();
            return _breakpoints.Remove(breakpoint);
        }

        /// <summary>
        /// Removes all breakpoints
        /// </summary>
        public void ClearBreakpoints()
        {
            ThrowIfDisposed();
            _breakpoints.Clear();
        }

        /// <summary>
        /// Gets all breakpoints
        /// </summary>
        public IReadOnlyList<Breakpoint> GetBreakpoints()
        {
            ThrowIfDisposed();
            return _breakpoints.AsReadOnly();
        }

        /// <summary>
        /// Pauses execution
        /// </summary>
        public void Pause()
        {
            ThrowIfDisposed();
            _isPaused = true;
            _state = ExecutionState.Paused;
        }

        /// <summary>
        /// Resumes execution
        /// </summary>
        public void Resume()
        {
            ThrowIfDisposed();
            _isPaused = false;
            _state = ExecutionState.Running;
        }

        /// <summary>
        /// Halts execution
        /// </summary>
        public void Halt(string? reason = null)
        {
            ThrowIfDisposed();
            _isHalted = true;
            _isRunning = false;
            _executionTimer.Stop();
            _state = ExecutionState.Halted;

            ExecutionHalted?.Invoke(this, new VdbeHaltedEventArgs(reason, _programCounter, _totalSteps));
        }

        /// <summary>
        /// Gets execution statistics
        /// </summary>
        public ExecutionStatistics GetStatistics()
        {
            ThrowIfDisposed();

            return new ExecutionStatistics
            {
                TotalOperations = _totalOperations,
                TotalSteps = _totalSteps,
                TotalExecutionTime = _executionTimer.Elapsed,
                ProgramSize = _operations.Count,
                ProgramCounter = _programCounter,
                State = _state,
                OpcodeCounts = new Dictionary<OpCode, long>(_opcodeCounts),
                OpcodeTimes = new Dictionary<OpCode, TimeSpan>(_opcodeTimes),
                BreakpointCount = _breakpoints.Count,
                ExecutorStatistics = _executor.GetStatistics(),
                ProfilerStatistics = _profiler.GetStatistics()
            };
        }

        /// <summary>
        /// Optimizes the program
        /// </summary>
        public OptimizationResult Optimize()
        {
            ThrowIfDisposed();
            ThrowIfRunning();

            var optimizer = new ProgramOptimizer();
            var result = optimizer.Optimize(_operations);

            if (result.IsOptimized)
            {
                _operations.Clear();
                _operations.AddRange(result.OptimizedOperations);
            }

            return result;
        }

        /// <summary>
        /// Validates the program
        /// </summary>
        public ValidationResult Validate()
        {
            ThrowIfDisposed();

            var validator = new ProgramValidator();
            return validator.Validate(_operations);
        }

        /// <summary>
        /// Exports the program to a readable format
        /// </summary>
        public string ExportProgram(bool includeStatistics = false)
        {
            ThrowIfDisposed();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("VDBE Program:");
            sb.AppendLine($"Operations: {_operations.Count}");
            sb.AppendLine($"State: {_state}");
            sb.AppendLine();

            for (int i = 0; i < _operations.Count; i++)
            {
                var op = _operations[i];
                var marker = i == _programCounter ? ">>>" : "   ";
                var count = _opcodeCounts.TryGetValue(op.Opcode, out var c) ? c : 0;
                var time = _opcodeTimes.TryGetValue(op.Opcode, out var t) ? $"{t.TotalMilliseconds:F3}ms" : "0ms";

                sb.AppendLine($"{marker} [{i:D4}] {op,-50} Count: {count}, Time: {time}");

                if (includeStatistics)
                {
                    // Add detailed statistics for this operation
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Internal step implementation
        /// </summary>
        private async Task<ExecutionStepResult> StepInternalAsync(CancellationToken cancellationToken)
        {
            if (_isHalted || _programCounter >= _operations.Count)
            {
                return ExecutionStepResult.Halted;
            }

            if (_isPaused)
            {
                return ExecutionStepResult.Paused;
            }

            // Check for breakpoints
            if (_mode == ExecutionMode.Debug || _isStepping)
            {
                var breakpoint = CheckBreakpoints();
                if (breakpoint != null)
                {
                    BreakpointHit?.Invoke(this, new VdbeBreakpointEventArgs(breakpoint, _currentOperation, _programCounter));
                    return ExecutionStepResult.Breakpoint;
                }
            }

            _currentOperation = _operations[_programCounter];
            _context.ProgramCounter = _programCounter;

            var stepStartTime = DateTime.UtcNow;

            try
            {
                var result = _executor.Execute(_context, _currentOperation);

                // Update statistics
                _totalSteps++;
                _totalOperations++;
                UpdateOpcodeStatistics(_currentOperation.Opcode, stepStartTime);

                // Update program counter if not handled by the operation
                if (_context.ProgramCounter == _programCounter)
                {
                    _programCounter++;
                }
                else
                {
                    _programCounter = _context.ProgramCounter;
                }

                // Check if execution should halt
                if (_context.IsHalted)
                {
                    _isHalted = true;
                    Halt(_context.ErrorMessage);
                    return ExecutionStepResult.Halted;
                }

                // Raise step completed event
                StepCompleted?.Invoke(this, new VdbeStepEventArgs(_currentOperation, _programCounter - 1, _totalSteps, _context));

                return result == Result.OK ? ExecutionStepResult.Continue : ExecutionStepResult.Error;
            }
            catch (Exception ex)
            {
                _lastException = ex;
                _state = ExecutionState.Error;
                ErrorOccurred?.Invoke(this, new VdbeErrorEventArgs(ex, _currentOperation, _programCounter));
                return ExecutionStepResult.Error;
            }
            finally
            {
                _currentOperation = null;
            }
        }

        /// <summary>
        /// Checks for breakpoints at the current position
        /// </summary>
        private Breakpoint? CheckBreakpoints()
        {
            foreach (var breakpoint in _breakpoints)
            {
                if (!breakpoint.IsEnabled) continue;

                bool hit = breakpoint.Type switch
                {
                    BreakpointType.Address => breakpoint.Address == _programCounter,
                    BreakpointType.Opcode => _currentOperation?.Opcode == breakpoint.TargetOpcode,
                    _ => false
                };

                if (hit && EvaluateBreakpointCondition(breakpoint))
                {
                    return breakpoint;
                }
            }

            return null;
        }

        /// <summary>
        /// Evaluates breakpoint condition
        /// </summary>
        private bool EvaluateBreakpointCondition(Breakpoint breakpoint)
        {
            if (string.IsNullOrEmpty(breakpoint.Condition))
                return true;

            // Simplified condition evaluation - in a full implementation this would
            // use a proper expression evaluator
            try
            {
                // This is a placeholder for proper condition evaluation
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Updates opcode statistics
        /// </summary>
        private void UpdateOpcodeStatistics(OpCode opcode, DateTime startTime)
        {
            var duration = DateTime.UtcNow - startTime;

            _opcodeCounts.TryGetValue(opcode, out var count);
            _opcodeCounts[opcode] = count + 1;

            _opcodeTimes.TryGetValue(opcode, out var totalTime);
            _opcodeTimes[opcode] = totalTime + duration;
        }

        /// <summary>
        /// Creates execution result
        /// </summary>
        private ExecutionResult CreateExecutionResult()
        {
            return new ExecutionResult
            {
                IsSuccess = _state == ExecutionState.Completed && _lastException == null,
                State = _state,
                TotalSteps = _totalSteps,
                TotalOperations = _totalOperations,
                ExecutionTime = _executionTimer.Elapsed,
                ReturnCode = _context.ReturnCode,
                ErrorMessage = _context.ErrorMessage,
                ResultRows = _context.ResultRows.Count,
                Statistics = GetStatistics()
            };
        }

        /// <summary>
        /// Throws if the object is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_executionLock == null)
                throw new ObjectDisposedException(nameof(VdbeProgram));
        }

        /// <summary>
        /// Throws if the program is running
        /// </summary>
        private void ThrowIfRunning()
        {
            if (_isRunning)
                throw new InvalidOperationException("Cannot modify program while it is running");
        }

        /// <summary>
        /// Disposes the program
        /// </summary>
        public void Dispose()
        {
            if (_executionLock == null) return;

            _executionLock.Dispose();
            _executor?.Dispose();
            _context?.Reset();
            _profiler?.Dispose();
        }
    }

    #region Supporting Types

    /// <summary>
    /// Execution state enumeration
    /// </summary>
    public enum ExecutionState
    {
        Created,
        Ready,
        Running,
        Paused,
        Completed,
        Halted,
        Error
    }

    /// <summary>
    /// Execution mode enumeration
    /// </summary>
    public enum ExecutionMode
    {
        Normal,
        Stepping,
        Debug,
        Profile
    }

    /// <summary>
    /// Step result enumeration
    /// </summary>
    public enum ExecutionStepResult
    {
        Continue,
        Halted,
        Paused,
        Error,
        Breakpoint
    }

    /// <summary>
    /// Breakpoint for debugging
    /// </summary>
    public sealed class Breakpoint
    {
        public int Address { get; }
        public BreakpointType Type { get; }
        public string? Condition { get; }
        public OpCode TargetOpcode { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int HitCount { get; private set; }

        public Breakpoint(int address, BreakpointType type, string? condition = null)
        {
            Address = address;
            Type = type;
            Condition = condition;
        }

        public void IncrementHitCount() => HitCount++;

        public override string ToString()
        {
            return Type switch
            {
                BreakpointType.Address => $"Breakpoint at {Address}",
                BreakpointType.Opcode => $"Breakpoint on {TargetOpcode}",
                _ => "Breakpoint"
            };
        }
    }

    /// <summary>
    /// Breakpoint type enumeration
    /// </summary>
    public enum BreakpointType
    {
        Address,
        Opcode,
        Condition
    }

    /// <summary>
    /// Execution result
    /// </summary>
    public sealed class ExecutionResult
    {
        public bool IsSuccess { get; init; }
        public ExecutionState State { get; init; }
        public long TotalSteps { get; init; }
        public long TotalOperations { get; init; }
        public TimeSpan ExecutionTime { get; init; }
        public int ReturnCode { get; init; }
        public string? ErrorMessage { get; init; }
        public int ResultRows { get; init; }
        public ExecutionStatistics Statistics { get; init; } = new();

        public override string ToString()
        {
            return $"Execution Result: {(IsSuccess ? "Success" : "Failed")}, {TotalSteps} steps in {ExecutionTime.TotalMilliseconds:F2}ms";
        }
    }

    /// <summary>
    /// Step result with detailed information
    /// </summary>
    public sealed class VdbeStepResult
    {
        public int ProgramCounter { get; init; }
        public VdbeOp? Operation { get; init; }
        public ExecutionStepResult Result { get; init; }
        public VdbeContext Context { get; init; } = null!;
        public ExecutionState State { get; init; }
    }

    #endregion

    #region Event Arguments

    /// <summary>
    /// Event arguments for step completion
    /// </summary>
    public sealed class VdbeStepEventArgs : EventArgs
    {
        public VdbeOp Operation { get; }
        public int Address { get; }
        public long StepNumber { get; }
        public VdbeContext Context { get; }

        public VdbeStepEventArgs(VdbeOp operation, int address, long stepNumber, VdbeContext context)
        {
            Operation = operation;
            Address = address;
            StepNumber = stepNumber;
            Context = context;
        }
    }

    /// <summary>
    /// Event arguments for breakpoint hits
    /// </summary>
    public sealed class VdbeBreakpointEventArgs : EventArgs
    {
        public Breakpoint Breakpoint { get; }
        public VdbeOp? Operation { get; }
        public int ProgramCounter { get; }

        public VdbeBreakpointEventArgs(Breakpoint breakpoint, VdbeOp? operation, int programCounter)
        {
            Breakpoint = breakpoint;
            Operation = operation;
            ProgramCounter = programCounter;
        }
    }

    /// <summary>
    /// Event arguments for errors
    /// </summary>
    public sealed class VdbeErrorEventArgs : EventArgs
    {
        public Exception Exception { get; }
        public VdbeOp? Operation { get; }
        public int ProgramCounter { get; }

        public VdbeErrorEventArgs(Exception exception, VdbeOp? operation, int programCounter)
        {
            Exception = exception;
            Operation = operation;
            ProgramCounter = programCounter;
        }
    }

    /// <summary>
    /// Event arguments for execution halting
    /// </summary>
    public sealed class VdbeHaltedEventArgs : EventArgs
    {
        public string? Reason { get; }
        public int ProgramCounter { get; }
        public long TotalSteps { get; }

        public VdbeHaltedEventArgs(string? reason, int programCounter, long totalSteps)
        {
            Reason = reason;
            ProgramCounter = programCounter;
            TotalSteps = totalSteps;
        }
    }

    #endregion
}