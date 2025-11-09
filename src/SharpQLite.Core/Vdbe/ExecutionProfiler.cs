using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace SharpQLite.Vdbe
{
    /// <summary>
    /// High-performance execution profiler for VDBE programs.
    /// Provides detailed timing, memory usage, and performance analysis.
    /// </summary>
    public sealed class ExecutionProfiler : IDisposable
    {
        private readonly List<ProfileEntry> _entries;
        private readonly Dictionary<OpCode, ProfileStatistics> _opcodeStats;
        private readonly Dictionary<int, ProfileStatistics> _addressStats;
        private readonly Stack<ProfileEntry> _activeEntries;
        private readonly PerformanceCounter _memoryCounter;
        private readonly Stopwatch _totalTimer;
        private bool _isEnabled;
        private bool _disposed;

        /// <summary>
        /// Gets or sets whether profiling is enabled
        /// </summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set => _isEnabled = value;
        }

        /// <summary>
        /// Gets the total execution time
        /// </summary>
        public TimeSpan TotalExecutionTime => _totalTimer.Elapsed;

        /// <summary>
        /// Gets the number of profiled operations
        /// </summary>
        public int ProfiledOperations => _entries.Count;

        /// <summary>
        /// Gets the peak memory usage
        /// </summary>
        public long PeakMemoryUsage => _memoryCounter.PeakUsage;

        /// <summary>
        /// Initializes a new execution profiler
        /// </summary>
        public ExecutionProfiler()
        {
            _entries = new List<ProfileEntry>();
            _opcodeStats = new Dictionary<OpCode, ProfileStatistics>();
            _addressStats = new Dictionary<int, ProfileStatistics>();
            _activeEntries = new Stack<ProfileEntry>();
            _memoryCounter = new PerformanceCounter();
            _totalTimer = new Stopwatch();
            _isEnabled = true;
        }

        /// <summary>
        /// Starts profiling an operation
        /// </summary>
        public ProfileSession StartOperation(VdbeOp operation, int address)
        {
            if (!_isEnabled || _disposed) return ProfileSession.Disabled;

            var entry = new ProfileEntry
            {
                OpCode = operation.Opcode,
                Address = address,
                StartTime = DateTime.UtcNow,
                StartMemory = _memoryCounter.CurrentUsage,
                ThreadId = Environment.CurrentManagedThreadId
            };

            _activeEntries.Push(entry);
            return new ProfileSession(this, entry);
        }

        /// <summary>
        /// Ends profiling an operation
        /// </summary>
        internal void EndOperation(ProfileEntry entry)
        {
            if (!_isEnabled || _disposed) return;

            entry.EndTime = DateTime.UtcNow;
            entry.EndMemory = _memoryCounter.CurrentUsage;
            entry.Duration = entry.EndTime - entry.StartTime;
            entry.MemoryDelta = entry.EndMemory - entry.StartMemory;

            _entries.Add(entry);
            UpdateStatistics(entry);

            _activeEntries.TryPop(out _);
        }

        /// <summary>
        /// Starts overall profiling
        /// </summary>
        public void StartProfiling()
        {
            if (!_isEnabled || _disposed) return;
            _totalTimer.Start();
            _memoryCounter.Start();
        }

        /// <summary>
        /// Stops overall profiling
        /// </summary>
        public void StopProfiling()
        {
            _totalTimer.Stop();
            _memoryCounter.Stop();
        }

        /// <summary>
        /// Resets all profiling data
        /// </summary>
        public void Reset()
        {
            _entries.Clear();
            _opcodeStats.Clear();
            _addressStats.Clear();
            _activeEntries.Clear();
            _totalTimer.Reset();
            _memoryCounter.Reset();
        }

        /// <summary>
        /// Gets statistics for a specific opcode
        /// </summary>
        public ProfileStatistics? GetOpcodeStatistics(OpCode opcode)
        {
            return _opcodeStats.TryGetValue(opcode, out var stats) ? stats : null;
        }

        /// <summary>
        /// Gets statistics for a specific address
        /// </summary>
        public ProfileStatistics? GetAddressStatistics(int address)
        {
            return _addressStats.TryGetValue(address, out var stats) ? stats : null;
        }

        /// <summary>
        /// Gets all opcode statistics
        /// </summary>
        public IReadOnlyDictionary<OpCode, ProfileStatistics> GetAllOpcodeStatistics()
        {
            return new Dictionary<OpCode, ProfileStatistics>(_opcodeStats);
        }

        /// <summary>
        /// Gets all address statistics
        /// </summary>
        public IReadOnlyDictionary<int, ProfileStatistics> GetAllAddressStatistics()
        {
            return new Dictionary<int, ProfileStatistics>(_addressStats);
        }

        /// <summary>
        /// Gets the slowest operations
        /// </summary>
        public IEnumerable<ProfileEntry> GetSlowestOperations(int count = 10)
        {
            return _entries.OrderByDescending(e => e.Duration).Take(count);
        }

        /// <summary>
        /// Gets operations with highest memory usage
        /// </summary>
        public IEnumerable<ProfileEntry> GetMemoryIntensiveOperations(int count = 10)
        {
            return _entries.OrderByDescending(e => e.MemoryDelta).Take(count);
        }

        /// <summary>
        /// Generates a performance report
        /// </summary>
        public PerformanceReport GenerateReport()
        {
            return new PerformanceReport
            {
                TotalExecutionTime = _totalTimer.Elapsed,
                TotalOperations = _entries.Count,
                PeakMemoryUsage = _memoryCounter.PeakUsage,
                OpcodeStatistics = new Dictionary<OpCode, ProfileStatistics>(_opcodeStats),
                SlowestOperations = GetSlowestOperations(10).ToList(),
                MemoryIntensiveOperations = GetMemoryIntensiveOperations(10).ToList(),
                MemoryUsageGraph = GenerateMemoryUsageGraph(),
                TimelineData = GenerateTimelineData()
            };
        }

        /// <summary>
        /// Exports profiling data to CSV
        /// </summary>
        public string ExportToCsv()
        {
            var csv = new System.Text.StringBuilder();
            csv.AppendLine("Address,OpCode,StartTime,EndTime,Duration(ms),MemoryDelta,ThreadId");

            foreach (var entry in _entries)
            {
                csv.AppendLine($"{entry.Address},{entry.Opcode},{entry.StartTime:yyyy-MM-dd HH:mm:ss.fff},{entry.EndTime:yyyy-MM-dd HH:mm:ss.fff},{entry.Duration.TotalMilliseconds:F3},{entry.MemoryDelta},{entry.ThreadId}");
            }

            return csv.ToString();
        }

        /// <summary>
        /// Updates statistics for a profile entry
        /// </summary>
        private void UpdateStatistics(ProfileEntry entry)
        {
            // Update opcode statistics
            if (!_opcodeStats.TryGetValue(entry.OpCode, out var opStats))
            {
                opStats = new ProfileStatistics();
                _opcodeStats[entry.OpCode] = opStats;
            }

            opStats.Count++;
            opStats.TotalTime += entry.Duration;
            opStats.TotalMemoryDelta += entry.MemoryDelta;
            if (entry.Duration > opStats.MaxTime) opStats.MaxTime = entry.Duration;
            if (entry.Duration < opStats.MinTime) opStats.MinTime = entry.Duration;

            // Update address statistics
            if (!_addressStats.TryGetValue(entry.Address, out var addrStats))
            {
                addrStats = new ProfileStatistics();
                _addressStats[entry.Address] = addrStats;
            }

            addrStats.Count++;
            addrStats.TotalTime += entry.Duration;
            addrStats.TotalMemoryDelta += entry.MemoryDelta;
            if (entry.Duration > addrStats.MaxTime) addrStats.MaxTime = entry.Duration;
            if (entry.Duration < addrStats.MinTime) addrStats.MinTime = entry.Duration;
        }

        /// <summary>
        /// Generates memory usage graph data
        /// </summary>
        private List<MemoryUsagePoint> GenerateMemoryUsageGraph()
        {
            var points = new List<MemoryUsagePoint>();
            var currentTime = TimeSpan.Zero;

            foreach (var entry in _entries.OrderBy(e => e.StartTime))
            {
                points.Add(new MemoryUsagePoint
                {
                    Time = currentTime,
                    MemoryUsage = entry.StartMemory
                });

                currentTime += entry.Duration;
                points.Add(new MemoryUsagePoint
                {
                    Time = currentTime,
                    MemoryUsage = entry.EndMemory
                });
            }

            return points;
        }

        /// <summary>
        /// Generates timeline data
        /// </summary>
        private List<TimelineEntry> GenerateTimelineData()
        {
            var timeline = new List<TimelineEntry>();
            var currentTime = TimeSpan.Zero;

            foreach (var entry in _entries.OrderBy(e => e.StartTime))
            {
                timeline.Add(new TimelineEntry
                {
                    OpCode = entry.OpCode,
                    Address = entry.Address,
                    StartTime = currentTime,
                    EndTime = currentTime + entry.Duration,
                    MemoryDelta = entry.MemoryDelta
                });

                currentTime += entry.Duration;
            }

            return timeline;
        }

        /// <summary>
        /// Disposes the profiler
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _memoryCounter?.Dispose();
            _totalTimer?.Stop();
            _disposed = true;
        }
    }

    /// <summary>
    /// Represents a profiling session for a single operation
    /// </summary>
    public sealed class ProfileSession : IDisposable
    {
        private readonly ExecutionProfiler _profiler;
        private readonly ProfileEntry _entry;
        private bool _disposed;

        public static ProfileSession Disabled { get; } = new ProfileSession();

        private ProfileSession()
        {
            _profiler = null!;
            _entry = null!;
        }

        public ProfileSession(ExecutionProfiler profiler, ProfileEntry entry)
        {
            _profiler = profiler;
            _entry = entry;
        }

        public void Dispose()
        {
            if (_disposed) return;

            _profiler?.EndOperation(_entry);
            _disposed = true;
        }
    }

    /// <summary>
    /// Represents a single profiled operation
    /// </summary>
    public sealed class ProfileEntry
    {
        public OpCode OpCode { get; init; }
        public int Address { get; init; }
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; set; }
        public TimeSpan Duration { get; set; }
        public long StartMemory { get; init; }
        public long EndMemory { get; set; }
        public long MemoryDelta { get; set; }
        public int ThreadId { get; init; }

        public override string ToString()
        {
            return $"[{Address:D4}] {OpCode}: {Duration.TotalMilliseconds:F3}ms, Memory: {MemoryDelta:+#,##0;-#,##0;0} bytes";
        }
    }

    /// <summary>
    /// Statistics for a group of operations
    /// </summary>
    public sealed class ProfileStatistics
    {
        public long Count { get; set; }
        public TimeSpan TotalTime { get; set; }
        public TimeSpan MinTime { get; set; } = TimeSpan.MaxValue;
        public TimeSpan MaxTime { get; set; }
        public TimeSpan AverageTime => Count > 0 ? TimeSpan.FromTicks(TotalTime.Ticks / Count) : TimeSpan.Zero;
        public long TotalMemoryDelta { get; set; }
        public long AverageMemoryDelta => Count > 0 ? TotalMemoryDelta / Count : 0;

        public override string ToString()
        {
            return $"Count: {Count}, Avg: {AverageTime.TotalMilliseconds:F3}ms, Total: {TotalTime.TotalMilliseconds:F3}ms, Memory: {AverageMemoryDelta:+#,##0;-#,##0;0} bytes avg";
        }
    }

    /// <summary>
    /// Performance report containing comprehensive profiling data
    /// </summary>
    public sealed class PerformanceReport
    {
        public TimeSpan TotalExecutionTime { get; init; }
        public int TotalOperations { get; init; }
        public long PeakMemoryUsage { get; init; }
        public Dictionary<OpCode, ProfileStatistics> OpcodeStatistics { get; init; } = new();
        public List<ProfileEntry> SlowestOperations { get; init; } = new();
        public List<ProfileEntry> MemoryIntensiveOperations { get; init; } = new();
        public List<MemoryUsagePoint> MemoryUsageGraph { get; init; } = new();
        public List<TimelineEntry> TimelineData { get; init; } = new();

        public override string ToString()
        {
            return $"Performance Report: {TotalOperations} operations in {TotalExecutionTime.TotalMilliseconds:F2}ms, Peak memory: {PeakMemoryUsage:N0} bytes";
        }
    }

    /// <summary>
    /// Memory usage point for graphing
    /// </summary>
    public sealed class MemoryUsagePoint
    {
        public TimeSpan Time { get; init; }
        public long MemoryUsage { get; init; }
    }

    /// <summary>
    /// Timeline entry for execution visualization
    /// </summary>
    public sealed class TimelineEntry
    {
        public OpCode OpCode { get; init; }
        public int Address { get; init; }
        public TimeSpan StartTime { get; init; }
        public TimeSpan EndTime { get; init; }
        public long MemoryDelta { get; init; }
        public TimeSpan Duration => EndTime - StartTime;
    }

    /// <summary>
    /// Performance counter for memory monitoring
    /// </summary>
    internal sealed class PerformanceCounter : IDisposable
    {
        private readonly Timer _timer;
        private long _currentUsage;
        private long _peakUsage;
        private bool _isRunning;
        private bool _disposed;

        public long CurrentUsage => _currentUsage;
        public long PeakUsage => _peakUsage;

        public PerformanceCounter()
        {
            _timer = new Timer(UpdateMemoryUsage, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
        }

        public void Start()
        {
            if (_disposed) return;
            _isRunning = true;
            UpdateMemoryUsage(null);
        }

        public void Stop()
        {
            _isRunning = false;
        }

        public void Reset()
        {
            _currentUsage = 0;
            _peakUsage = 0;
        }

        private void UpdateMemoryUsage(object? state)
        {
            if (!_isRunning || _disposed) return;

            try
            {
                // Get current memory usage
                _currentUsage = GC.GetTotalMemory(false);
                if (_currentUsage > _peakUsage)
                {
                    _peakUsage = _currentUsage;
                }
            }
            catch
            {
                // Ignore errors in memory monitoring
            }
        }

        public void Dispose()
        {
            if (_disposed) return;

            _timer?.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Program optimizer for VDBE programs
    /// </summary>
    public sealed class ProgramOptimizer
    {
        public OptimizationResult Optimize(List<VdbeOp> operations)
        {
            var optimized = new List<VdbeOp>(operations);
            var optimizations = new List<Optimization>();

            // Perform various optimizations
            OptimizeConstantFolding(optimized, optimizations);
            OptimizeDeadCodeElimination(optimized, optimizations);
            OptimizeJumpChaining(optimized, optimizations);
            OptimizeRegisterAllocation(optimized, optimizations);

            return new OptimizationResult
            {
                OriginalOperations = operations.ToList(),
                OptimizedOperations = optimized,
                Optimizations = optimizations,
                IsOptimized = optimizations.Count > 0,
                ReductionRatio = 1.0 - (double)optimized.Count / operations.Count
            };
        }

        private void OptimizeConstantFolding(List<VdbeOp> operations, List<Optimization> optimizations)
        {
            // Simplify constant arithmetic operations
            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];
                if (op.Opcode == OpCode.Add && op.P1 >= 0 && op.P2 >= 0)
                {
                    // Check if both operands are constants
                    // This is a simplified implementation
                }
            }
        }

        private void OptimizeDeadCodeElimination(List<VdbeOp> operations, List<Optimization> optimizations)
        {
            // Remove unreachable code
            var reachable = new HashSet<int>();
            var workList = new Queue<int>();
            workList.Enqueue(0);

            while (workList.Count > 0)
            {
                var addr = workList.Dequeue();
                if (!reachable.Add(addr)) continue;
                if (addr >= operations.Count) continue;

                var op = operations[addr];

                // Check if this is a jump operation
                if (op.IsJump && op.P2 >= 0 && op.P2 < operations.Count)
                {
                    workList.Enqueue(op.P2);
                }

                // Add next instruction to work list
                if (!op.IsJump)
                {
                    workList.Enqueue(addr + 1);
                }
            }

            // Remove unreachable operations
            var removed = 0;
            for (int i = operations.Count - 1; i >= 0; i--)
            {
                if (!reachable.Contains(i))
                {
                    operations.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0)
            {
                optimizations.Add(new Optimization
                {
                    Type = OptimizationType.DeadCodeElimination,
                    Description = $"Removed {removed} unreachable operations",
                    Impact = removed
                });
            }
        }

        private void OptimizeJumpChaining(List<VdbeOp> operations, List<Optimization> optimizations)
        {
            // Optimize consecutive jump operations
            for (int i = 0; i < operations.Count - 1; i++)
            {
                var current = operations[i];
                var next = operations[i + 1];

                if (current.Opcode == OpCode.Goto && next.Opcode == OpCode.Goto)
                {
                    // Chain jumps: goto A; goto B -> goto B
                    operations[i] = current with { P2 = next.P2 };
                    operations.RemoveAt(i + 1);
                    optimizations.Add(new Optimization
                    {
                        Type = OptimizationType.JumpChaining,
                        Description = $"Chained jump operations at address {i}",
                        Impact = 1
                    });
                    i--; // Recheck this position
                }
            }
        }

        private void OptimizeRegisterAllocation(List<VdbeOp> operations, List<Optimization> optimizations)
        {
            // Optimize register usage by identifying unused registers
            var usedRegisters = new HashSet<int>();

            foreach (var op in operations)
            {
                if (op.P1 >= 0) usedRegisters.Add(op.P1);
                if (op.P2 >= 0) usedRegisters.Add(op.P2);
                if (op.P3 >= 0) usedRegisters.Add(op.P3);
            }

            // This is a simplified implementation
            // A full implementation would perform register allocation optimization
        }
    }

    /// <summary>
    /// Result of program optimization
    /// </summary>
    public sealed class OptimizationResult
    {
        public List<VdbeOp> OriginalOperations { get; init; } = new();
        public List<VdbeOp> OptimizedOperations { get; init; } = new();
        public List<Optimization> Optimizations { get; init; } = new();
        public bool IsOptimized { get; init; }
        public double ReductionRatio { get; init; }

        public override string ToString()
        {
            return $"Optimization: {Optimizations.Count} optimizations, {ReductionRatio:P1} reduction";
        }
    }

    /// <summary>
    /// Represents a single optimization applied
    /// </summary>
    public sealed class Optimization
    {
        public OptimizationType Type { get; init; }
        public string Description { get; init; } = string.Empty;
        public int Impact { get; init; }
    }

    /// <summary>
    /// Types of optimizations
    /// </summary>
    public enum OptimizationType
    {
        ConstantFolding,
        DeadCodeElimination,
        JumpChaining,
        RegisterAllocation,
        LoopOptimization,
        CommonSubexpressionElimination
    }

    /// <summary>
    /// Program validator for VDBE programs
    /// </summary>
    public sealed class ProgramValidator
    {
        public ValidationResult Validate(List<VdbeOp> operations)
        {
            var errors = new List<ValidationError>();
            var warnings = new List<ValidationWarning>();

            // Validate jump targets
            ValidateJumpTargets(operations, errors);

            // Validate register usage
            ValidateRegisterUsage(operations, warnings);

            // Validate cursor usage
            ValidateCursorUsage(operations, errors, warnings);

            // Validate program structure
            ValidateProgramStructure(operations, errors, warnings);

            return new ValidationResult
            {
                IsValid = errors.Count == 0,
                Errors = errors,
                Warnings = warnings,
                TotalOperations = operations.Count
            };
        }

        private void ValidateJumpTargets(List<VdbeOp> operations, List<ValidationError> errors)
        {
            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];

                if (op.IsJump && op.P2 >= 0)
                {
                    if (op.P2 >= operations.Count)
                    {
                        errors.Add(new ValidationError
                        {
                            Address = i,
                            Operation = op,
                            Message = $"Jump target {op.P2} is out of bounds",
                            Severity = ValidationSeverity.Error
                        });
                    }
                }
            }
        }

        private void ValidateRegisterUsage(List<VdbeOp> operations, List<ValidationWarning> warnings)
        {
            var definedRegisters = new HashSet<int>();

            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];

                // Check for use of undefined registers
                if (op.P1 >= 0 && !definedRegisters.Contains(op.P1) && ReadsRegister(op.Opcode, 1))
                {
                    warnings.Add(new ValidationWarning
                    {
                        Address = i,
                        Operation = op,
                        Message = $"Potential use of undefined register {op.P1}",
                        Severity = ValidationSeverity.Warning
                    });
                }

                if (op.P2 >= 0 && !definedRegisters.Contains(op.P2) && ReadsRegister(op.Opcode, 2))
                {
                    warnings.Add(new ValidationWarning
                    {
                        Address = i,
                        Operation = op,
                        Message = $"Potential use of undefined register {op.P2}",
                        Severity = ValidationSeverity.Warning
                    });
                }

                // Track defined registers
                if (op.P1 >= 0 && WritesRegister(op.Opcode, 1))
                {
                    definedRegisters.Add(op.P1);
                }
                if (op.P2 >= 0 && WritesRegister(op.Opcode, 2))
                {
                    definedRegisters.Add(op.P2);
                }
                if (op.P3 >= 0 && WritesRegister(op.Opcode, 3))
                {
                    definedRegisters.Add(op.P3);
                }
            }
        }

        private void ValidateCursorUsage(List<VdbeOp> operations, List<ValidationError> errors, List<ValidationWarning> warnings)
        {
            var openCursors = new HashSet<int>();

            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];

                if (VdbeHelper.IsCursorOpen(op.Opcode))
                {
                    if (op.P1 >= 0)
                    {
                        openCursors.Add(op.P1);
                    }
                }
                else if (op.Opcode == OpCode.Close)
                {
                    if (op.P1 >= 0)
                    {
                        openCursors.Remove(op.P1);
                    }
                }
                else if (UsesCursor(op.Opcode))
                {
                    if (op.P1 >= 0 && !openCursors.Contains(op.P1))
                    {
                        errors.Add(new ValidationError
                        {
                            Address = i,
                            Operation = op,
                            Message = $"Use of unopened cursor {op.P1}",
                            Severity = ValidationSeverity.Error
                        });
                    }
                }
            }

            // Check for unclosed cursors
            if (openCursors.Count > 0)
            {
                warnings.Add(new ValidationWarning
                {
                    Address = operations.Count - 1,
                    Operation = operations[^1],
                    Message = $"{openCursors.Count} cursor(s) not closed at end of program",
                    Severity = ValidationSeverity.Warning
                });
            }
        }

        private void ValidateProgramStructure(List<VdbeOp> operations, List<ValidationError> errors, List<ValidationWarning> warnings)
        {
            // Check for halt instruction
            var hasHalt = operations.Any(op => op.Opcode == OpCode.Halt);
            if (!hasHalt)
            {
                warnings.Add(new ValidationWarning
                {
                    Address = operations.Count - 1,
                    Operation = operations[^1],
                    Message = "Program does not contain an explicit halt instruction",
                    Severity = ValidationSeverity.Info
                });
            }

            // Check for unreachable code after halt
            var haltIndex = operations.FindIndex(op => op.Opcode == OpCode.Halt);
            if (haltIndex >= 0 && haltIndex < operations.Count - 1)
            {
                warnings.Add(new ValidationWarning
                {
                    Address = haltIndex + 1,
                    Operation = operations[haltIndex + 1],
                    Message = $"Unreachable code after halt instruction at address {haltIndex}",
                    Severity = ValidationSeverity.Warning
                });
            }
        }

        private static bool ReadsRegister(OpCode opcode, int parameter) => opcode switch
        {
            OpCode.Copy or OpCode.Move when parameter == 1 => true,
            OpCode.Add or OpCode.Subtract or OpCode.Multiply or OpCode.Divide when parameter <= 2 => true,
            OpCode.GotoIfTrue or OpCode.GotoIfFalse or OpCode.GotoIfNotNull or OpCode.GotoIfNull when parameter == 1 => true,
            OpCode.Eq or OpCode.Ne or OpCode.Lt or OpCode.Le or OpCode.Gt or OpCode.Ge when parameter <= 2 => true,
            _ => false
        };

        private static bool WritesRegister(OpCode opcode, int parameter) => opcode switch
        {
            OpCode.Copy or OpCode.Move or OpCode.SCopy when parameter == 2 => true,
            OpCode.Integer or OpCode.Real or OpCode.String or OpCode.Null or OpCode.Blob when parameter == 2 => true,
            OpCode.Add or OpCode.Subtract or OpCode.Multiply or OpCode.Divide when parameter == 3 => true,
            OpCode.Eq or OpCode.Ne or OpCode.Lt or OpCode.Le or OpCode.Gt or OpCode.Ge when parameter == 3 => true,
            _ => false
        };

        private static bool UsesCursor(OpCode opcode) => VdbeHelper.IsDatabaseAccess(opcode) && !VdbeHelper.IsCursorOpen(opcode);
    }

    /// <summary>
    /// Result of program validation
    /// </summary>
    public sealed class ValidationResult
    {
        public bool IsValid { get; init; }
        public List<ValidationError> Errors { get; init; } = new();
        public List<ValidationWarning> Warnings { get; init; } = new();
        public int TotalOperations { get; init; }

        public override string ToString()
        {
            return $"Validation: {(IsValid ? "Valid" : "Invalid")}, {Errors.Count} errors, {Warnings.Count} warnings";
        }
    }

    /// <summary>
    /// Validation error
    /// </summary>
    public sealed class ValidationError
    {
        public int Address { get; init; }
        public VdbeOp Operation { get; init; }
        public string Message { get; init; } = string.Empty;
        public ValidationSeverity Severity { get; init; }
    }

    /// <summary>
    /// Validation warning
    /// </summary>
    public sealed class ValidationWarning
    {
        public int Address { get; init; }
        public VdbeOp Operation { get; init; }
        public string Message { get; init; } = string.Empty;
        public ValidationSeverity Severity { get; init; }
    }

    /// <summary>
    /// Validation severity
    /// </summary>
    public enum ValidationSeverity
    {
        Info,
        Warning,
        Error
    }
}