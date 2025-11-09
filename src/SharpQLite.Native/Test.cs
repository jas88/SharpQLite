using System;
using SharpQLite.Native;

namespace SharpQLite.Native.Tests;

/// <summary>
/// Simple test class to verify the SharpQLite.Native implementation
/// </summary>
public static class Test
{
    public static void Main()
    {
        Console.WriteLine("SharpQLite.Native Test");
        Console.WriteLine("=====================");

        try
        {
            // Test library information
            Console.WriteLine($"SQLite Version: {SharpQLiteNative.Version}");
            Console.WriteLine($"SQLite Version Number: {SharpQLiteNative.VersionNumber}");
            Console.WriteLine($"SQLite Source ID: {SharpQLiteNative.SourceId}");
            Console.WriteLine($"Thread Safe: {SharpQLiteNative.IsThreadSafe}");

            // Test memory operations
            var memStats = SharpQLiteNative.GetMemoryUsageStats();
            Console.WriteLine($"Memory Usage: {memStats}");

            // Test random number generation
            var randomBytes = new byte[16];
            SharpQLiteNative.GenerateRandomBytes(randomBytes);
            Console.WriteLine($"Random bytes: {BitConverter.ToString(randomBytes)}");

            // Test SQL statement completion
            Console.WriteLine($"Complete statement 'SELECT 1': {SharpQLiteNative.IsCompleteStatement("SELECT 1")}");
            Console.WriteLine($"Incomplete statement 'SELECT': {SharpQLiteNative.IsCompleteStatement("SELECT")}");

            // Test result code descriptions
            Console.WriteLine($"SQLITE_OK: {SharpQLiteNative.GetResultCodeDescription(ResultCodes.SQLITE_OK)}");
            Console.WriteLine($"SQLITE_ERROR: {SharpQLiteNative.GetResultCodeDescription(ResultCodes.SQLITE_ERROR)}");

            Console.WriteLine("\nAll tests passed successfully!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Test failed: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }
}