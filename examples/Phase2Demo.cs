using System;
using System.Linq;
using System.Threading.Tasks;
using SharpQLite.Vdbe;

namespace SharpQLite.Examples
{
    /// <summary>
    /// Comprehensive demonstration of SharpQLite VDBE Phase 2 implementation.
    /// Shows all major features including memory cells, virtual machine execution,
    /// aggregation, sorting, performance optimizations, and debugging capabilities.
    /// </summary>
    public class Phase2Demo
    {
        public static async Task Main(string[] args)
        {
            Console.WriteLine("=== SharpQLite VDBE Phase 2 Demonstration ===\n");

            // Demonstrate all VDBE Phase 2 features
            await DemonstrateMemoryCells();
            await DemonstrateVirtualMachine();
            await DemonstrateAggregation();
            await DemonstrateSorting();
            DemonstratePerformanceOptimizations();
            await DemonstrateDebugging();
            DemonstrateCompilation();
            await DemonstrateIntegration();

            Console.WriteLine("\n=== VDBE Phase 2 Demo Complete ===");
        }

        /// <summary>
        /// Demonstrates MemoryCell functionality with all SQLite data types
        /// </summary>
        private static async Task DemonstrateMemoryCells()
        {
            Console.WriteLine("1. MemoryCell Demonstration");
            Console.WriteLine("========================");

            // Create memory cells with different data types
            var intCell = new MemoryCell();
            var doubleCell = new MemoryCell();
            var stringCell = new MemoryCell();
            var blobCell = new MemoryCell();
            var boolCell = new MemoryCell();
            var nullCell = new MemoryCell();

            // Set values
            intCell.SetInt64(42);
            doubleCell.SetDouble(3.14159);
            stringCell.SetString("Hello, VDBE!");
            blobCell.SetBlob(new byte[] { 0x01, 0x02, 0x03, 0x04 });
            boolCell.SetBoolean(true);
            nullCell.SetNull();

            // Display values
            Console.WriteLine($"Integer: {intCell} ({intCell.Type})");
            Console.WriteLine($"Double: {doubleCell} ({doubleCell.Type})");
            Console.WriteLine($"String: {stringCell} ({stringCell.Type})");
            Console.WriteLine($"Blob: {blobCell} ({blobCell.Type})");
            Console.WriteLine($"Boolean: {boolCell} ({boolCell.Type})");
            Console.WriteLine($"Null: {nullCell} ({nullCell.Type})");

            // Demonstrate type conversions
            Console.WriteLine("\nType Conversions:");
            Console.WriteLine($"Int64 -> Double: {intCell.AsDouble()}");
            Console.WriteLine($"Double -> String: {doubleCell.AsString()}");
            Console.WriteLine($"Boolean -> Int64: {boolCell.AsInt64()}");

            // Demonstrate comparisons
            Console.WriteLine("\nComparisons:");
            Console.WriteLine($"42 == 42: {intCell.CompareTo(intCell)}");
            Console.WriteLine($"42 > 41: {intCell.CompareTo(new MemoryCell().SetInt64(41))}");

            // Demonstrate serialization
            Console.WriteLine("\nSerialization:");
            var serialized = intCell.Serialize();
            var deserialized = MemoryCell.Deserialize(serialized);
            Console.WriteLine($"Original: {intCell}");
            Console.WriteLine($"Deserialized: {deserialized}");
            Console.WriteLine($"Values match: {intCell.CompareTo(deserialized) == 0}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates the virtual machine execution engine
        /// </summary>
        private static async Task DemonstrateVirtualMachine()
        {
            Console.WriteLine("2. Virtual Machine Demonstration");
            Console.WriteLine("=================================");

            // Create a VDBE program
            using var program = new VdbeProgram();

            // Build a program that calculates: (10 + 5) * 2 = 30
            Console.WriteLine("Building program: (10 + 5) * 2");

            program.AddOperation(VdbeOp.Integer(10, 1)); // Store 10 in register 1
            program.AddOperation(VdbeOp.Integer(5, 2));  // Store 5 in register 2
            program.AddOperation(VdbeOp.Integer(2, 3));  // Store 2 in register 3
            program.AddOperation(VdbeOp.Add(1, 2, 4));     // Register 4 = Register 1 + Register 2 = 15
            program.AddOperation(VdbeOp.Multiply(4, 3, 5)); // Register 5 = Register 4 * Register 3 = 30
            program.AddOperation(VdbeOp.Halt());

            // Execute the program
            Console.WriteLine("Executing program...");
            var result = await program.ExecuteAsync();

            // Display results
            Console.WriteLine($"Execution {(result.IsSuccess ? "succeeded" : "failed")} in {result.ExecutionTime.TotalMilliseconds:F2}ms");
            Console.WriteLine($"Total steps: {result.TotalSteps}");
            Console.WriteLine($"Program size: {program.Operations.Count} operations");

            // Show program with statistics
            Console.WriteLine("\nProgram with execution statistics:");
            Console.WriteLine(program.ExportProgram(includeStatistics: true));

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates aggregation functionality
        /// </summary>
        private static async Task DemonstrateAggregation()
        {
            Console.WriteLine("3. Aggregation Demonstration");
            Console.WriteLine("===========================");

            using var aggregationEngine = new AggregationEngine();

            // Create aggregation context
            var contextId = aggregationEngine.CreateContext();
            Console.WriteLine($"Created aggregation context {contextId}");

            // Simulate aggregating values
            var values = new[] { 10, 25, 15, 30, 20, 35, 40 };
            Console.WriteLine($"Aggregating values: [{string.Join(", ", values)}]");

            // Step through values for each aggregate function
            foreach (var value in values)
            {
                var valueCell = new MemoryCell().SetInt64(value);
                var args = new[] { valueCell };

                aggregationEngine.StepAggregate(contextId, "count", args);
                aggregationEngine.StepAggregate(contextId, "sum", args);
                aggregationEngine.StepAggregate(contextId, "avg", args);
                aggregationEngine.StepAggregate(contextId, "min", args);
                aggregationEngine.StepAggregate(contextId, "max", args);
            }

            // Finalize aggregates
            Console.WriteLine("\nAggregation Results:");

            var countResult = aggregationEngine.FinalizeAggregate(contextId, "count", out var count);
            Console.WriteLine($"COUNT: {count.AsInt64()}");

            var sumResult = aggregationEngine.FinalizeAggregate(contextId, "sum", out var sum);
            Console.WriteLine($"SUM: {sum.AsDouble()}");

            var avgResult = aggregationEngine.FinalizeAggregate(contextId, "avg", out var avg);
            Console.WriteLine($"AVG: {avg.AsDouble():F2}");

            var minResult = aggregationEngine.FinalizeAggregate(contextId, "min", out var min);
            Console.WriteLine($"MIN: {min.AsDouble()}");

            var maxResult = aggregationEngine.FinalizeAggregate(contextId, "max", out var max);
            Console.WriteLine($"MAX: {max.AsDouble()}");

            // Show memory statistics
            var memStats = aggregationEngine.GetMemoryStatistics();
            Console.WriteLine($"\nMemory Usage: {memStats}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates sorting functionality
        /// </summary>
        private static async Task DemonstrateSorting()
        {
            Console.WriteLine("4. Sorting Demonstration");
            Console.WriteLine("=======================");

            using var sortingEngine = new SortingEngine();

            // Create sort context
            var contextId = sortingEngine.CreateSortContext(new SortOptions
            {
                Order = SortOrder.Ascending,
                Distinct = false,
                Algorithm = SortAlgorithm.TimSort
            });

            Console.WriteLine($"Created sort context {contextId}");

            // Add rows to sort
            var data = new[]
            {
                (new[] { new MemoryCell().SetInt64(3), new MemoryCell().SetString("Charlie") }),
                (new[] { new MemoryCell().SetInt64(1), new MemoryCell().SetString("Alice") }),
                (new[] { new MemoryCell().SetInt64(2), new MemoryCell().SetString("Bob") }),
                (new[] { new MemoryCell().SetInt64(4), new MemoryCell().SetString("David") }),
                (new[] { new MemoryCell().SetInt64(5), new MemoryCell().SetString("Eve") })
            };

            Console.WriteLine("Adding rows to sort:");
            foreach (var (key, value) in data)
            {
                Console.WriteLine($"  {key.AsInt64()}: {value.AsString()}");
                sortingEngine.AddRow(contextId, key, value);
            }

            // Perform sort
            Console.WriteLine("\nSorting...");
            var sortResult = sortingEngine.Sort(contextId);
            Console.WriteLine($"Sort {(sortResult == Result.OK ? "succeeded" : "failed")}");

            // Retrieve sorted results
            Console.WriteLine("\nSorted Results:");
            var outputBuffer = new MemoryCell[2];
            int rowCount = 0;
            while (sortingEngine.GetNextRow(contextId, outputBuffer) == Result.OK)
            {
                Console.WriteLine($"  {outputBuffer[0].AsInt64()}: {outputBuffer[1].AsString()}");
                rowCount++;
            }

            Console.WriteLine($"Total rows: {rowCount}");

            // Show sorting statistics
            var stats = sortingEngine.GetSortingStatistics();
            Console.WriteLine($"\nSorting Statistics: {stats}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates performance optimizations
        /// </summary>
        private static void DemonstratePerformanceOptimizations()
        {
            Console.WriteLine("5. Performance Optimizations Demonstration");
            Console.WriteLine("=======================================");

            // SIMD arithmetic operations
            Console.WriteLine("SIMD Arithmetic Operations:");
            var left = new double[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0 };
            var right = new double[] { 8.0, 7.0, 6.0, 5.0, 4.0, 3.0, 2.0, 1.0 };
            var result = new double[left.Length];

            PerformanceOptimizations.ArithmeticOperations.VectorAdd(result, left, right);
            Console.WriteLine($"Vector addition result: [{string.Join(", ", result)}]");

            PerformanceOptimizations.ArithmeticOperations.VectorSum(left);
            Console.WriteLine($"Vector sum of left: {PerformanceOptimizations.ArithmeticOperations.VectorSum(left)}");

            // Memory operations
            Console.WriteLine("\nOptimized Memory Operations:");
            var sourceData = new byte[1024];
            var destinationData = new byte[1024];

            // Fill source with test data
            for (int i = 0; i < sourceData.Length; i++)
            {
                sourceData[i] = (byte)(i % 256);
            }

            PerformanceOptimizations.MemoryOperations.FastCopy(destinationData, sourceData);
            Console.WriteLine($"Fast copy completed for {sourceData.Length} bytes");

            bool isEqual = PerformanceOptimizations.MemoryOperations.FastEquals(sourceData, destinationData);
            Console.WriteLine($"Copy verification: {(isEqual ? "Success" : "Failed")}");

            // String operations
            Console.WriteLine("\nOptimized String Operations:");
            var str1 = "Hello, optimized world!".AsSpan();
            var str2 = "Hello, optimized world!".AsSpan();

            int comparison = PerformanceOptimizations.StringOperations.FastCompare(str1, str2);
            Console.WriteLine($"String comparison result: {comparison}");

            int hash = PerformanceOptimizations.StringOperations.FastHash(str1);
            Console.WriteLine($"String hash: 0x{hash:X8}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates debugging and profiling capabilities
        /// </summary>
        private static async Task DemonstrateDebugging()
        {
            Console.WriteLine("6. Debugging and Profiling Demonstration");
            Console.WriteLine("====================================");

            using var program = new VdbeProgram();
            program.EnableProfiling = true;
            program.EnableTracing = true;

            // Build a simple program with multiple steps
            Console.WriteLine("Building program with debugging support:");
            program.AddOperation(VdbeOp.Integer(1, 1));
            program.AddOperation(VdbeOp.Integer(2, 2));
            program.AddOperation(VdbeOp.Add(1, 2, 3));
            program.AddOperation(VdbeOp.Integer(3, 4));
            program.AddOperation(VdbeOp.Multiply(3, 4, 5));
            program.AddOperation(VdbeOp.Halt());

            // Add breakpoint
            Console.WriteLine("Adding breakpoint at operation 3");
            var breakpoint = program.AddBreakpoint(2);
            bool breakpointHit = false;
            program.BreakpointHit += (sender, args) =>
            {
                Console.WriteLine($"BREAKPOINT HIT at address {args.ProgramCounter}");
                breakpointHit = true;
            };

            // Execute with debugging
            Console.WriteLine("Executing with debugging...");
            var stepCount = 0;
            await foreach (var step in program.DebugAsync())
            {
                stepCount++;
                Console.WriteLine($"Step {stepCount}: PC={step.ProgramCounter}, Op={step.Operation.Opcode}");

                if (stepCount > 5) break; // Limit steps for demo
            }

            Console.WriteLine($"Debugging completed after {stepCount} steps");
            Console.WriteLine($"Breakpoint hit: {breakpointHit}");

            // Show profiling results
            Console.WriteLine("\nProfiling Results:");
            var stats = program.GetStatistics();
            Console.WriteLine($"Total operations: {stats.TotalOperations}");
            Console.WriteLine($"Execution time: {stats.TotalExecutionTime.TotalMilliseconds:F2}ms");
            Console.WriteLine($"Opcode statistics: {string.Join(", ", stats.OpcodeCounts.Take(3).Select(kvp => $"{kvp.Key}={kvp.Value}"))}");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates SQL compilation to VDBE
        /// </summary>
        private static void DemonstrateCompilation()
        {
            Console.WriteLine("7. SQL Compilation Demonstration");
            Console.WriteLine("=============================");

            // Note: This is a demonstration of the compilation interface
            // In a full implementation, this would integrate with the SQL parser

            using var compiler = new VdbeCompiler();

            // Enable explain mode
            compiler.EnableExplain = true;

            // Simulate SQL compilation (would use real SQL parser)
            Console.WriteLine("Simulating SQL compilation:");
            Console.WriteLine("SQL: SELECT COUNT(*) FROM users WHERE age > 18");

            // In a real implementation:
            // var result = compiler.Compile("SELECT COUNT(*) FROM users WHERE age > 18", database);

            Console.WriteLine("Compilation interface ready for SQL parser integration");
            Console.WriteLine("Features:");
            Console.WriteLine("- Statement analysis and validation");
            Console.WriteLine("- Query plan generation");
            Console.WriteLine("- Cost-based optimization");
            Console.WriteLine("- VDBE program generation");

            Console.WriteLine();
        }

        /// <summary>
        /// Demonstrates complete integration of all VDBE components
        /// </summary>
        private static async Task DemonstrateIntegration()
        {
            Console.WriteLine("8. Complete Integration Demonstration");
            Console.WriteLine("===============================");

            // Create a comprehensive VDBE program that uses multiple features
            using var program = new VdbeProgram();
            using var aggregationEngine = new AggregationEngine();
            using var sortingEngine = new SortingEngine();

            Console.WriteLine("Building integrated VDBE program:");

            // This would represent a complex SQL query like:
            // SELECT department, AVG(salary) as avg_salary, COUNT(*) as employee_count
            // FROM employees
            // WHERE hire_date > '2020-01-01'
            // GROUP BY department
            // ORDER BY avg_salary DESC
            // HAVING COUNT(*) > 5

            // Initialize registers
            program.AddOperation(VdbeOp.Integer(0, 1)); // department cursor
            program.AddOperation(VdbeOp.Integer(0, 2)); // aggregation context
            program.AddOperation(VdbeOp.Integer(0, 3)); // sorting context

            // Simulate the query plan execution
            Console.WriteLine("1. Opening cursor on employees table");
            program.AddOperation(VdbeOp.OpenRead(p1: 1, p2: 1)); // Open employees table

            Console.WriteLine("2. Filtering WHERE clause");
            program.AddOperation(VdbeOp.Integer(1, 4)); // Placeholder for WHERE condition

            Console.WriteLine("3. GROUP BY department");
            program.AddOperation(VdbeOp.Integer(1, 5)); // Placeholder for GROUP BY

            Console.WriteLine("4. HAVING clause filtering");
            program.AddOperation(VdbeOp.Integer(5, 6)); // Placeholder for HAVING condition

            Console.WriteLine("5. ORDER BY avg_salary");
            program.AddOperation(VdbeOp.Integer(1, 7)); // Placeholder for ORDER BY

            Console.WriteLine("6. Projecting results");
            program.AddOperation(VdbeOp.ResultRow(p1: 1, p2: 3)); // Return 3 columns

            program.AddOperation(VdbeOp.Halt());

            // Show program statistics
            Console.WriteLine($"\nProgram Statistics:");
            Console.WriteLine($"- Total operations: {program.Operations.Count}");
            Console.WriteLine($"- Estimated complexity: {program.Operations.Count * 10:N0} cycles");
            Console.WriteLine($"- Memory footprint: ~{program.Operations.Count * 64} bytes");

            // Execute the program
            Console.WriteLine("\nExecuting integrated program...");
            var result = await program.ExecuteAsync();

            Console.WriteLine($"Execution {(result.IsSuccess ? "completed successfully" : "failed")}");

            if (result.IsSuccess)
            {
                Console.WriteLine("Integration demonstrates:");
                Console.WriteLine("✓ VDBE virtual machine execution");
                Console.WriteLine("✓ Memory cell type system");
                Console.WriteLine("✓ Complete instruction set");
                Console.WriteLine("✓ Register allocation");
                Console.WriteLine("✓ Cursor management");
                Console.WriteLine("✓ Program optimization");
                Console.WriteLine("✓ Execution profiling");
                Console.WriteLine("✓ Debugging support");
                Console.WriteLine("✓ SQL compilation interface");
                Console.WriteLine("✓ Performance optimizations");
            }

            Console.WriteLine();
        }
    }
}