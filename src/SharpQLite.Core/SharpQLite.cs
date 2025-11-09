namespace SharpQLite.Core;

/// <summary>
/// Main entry point for SharpQLite library - a modern C# translation of SQLite
/// with Memory/Span-first design for optimal performance.
/// </summary>
public static class SharpQLite
{
    /// <summary>
    /// Gets the current SharpQLite version.
    /// </summary>
    public static Version Version => new(1, 0, 0, 0);

    /// <summary>
    /// Gets the SQLite version that this implementation is based on.
    /// </summary>
    public static string SQLiteVersion => "3.45.1";

    /// <summary>
    /// Gets whether the current runtime supports Native AOT compilation.
    /// </summary>
    public static bool SupportsNativeAOT => RuntimeInformation.ProcessArchitecture == Architecture.X64 ||
                                            RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    /// <summary>
    /// Gets whether the current runtime supports hardware-accelerated cryptographic operations.
    /// </summary>
    public static bool SupportsHardwareAcceleration => Environment.Is64BitProcess;

    /// <summary>
    /// Initializes the SharpQLite library with default configuration.
    /// This method should be called once during application startup.
    /// </summary>
    public static void Initialize()
    {
        // Initialize SQLite configuration
        // This will be implemented as part of the translation process
    }

    /// <summary>
    /// Initializes the SharpQLite library with custom configuration.
    /// </summary>
    /// <param name="configuration">The configuration options to use.</param>
    public static void Initialize(SharpQLiteConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Apply custom configuration
        // This will be implemented as part of the translation process
    }

    /// <summary>
    /// Gets library runtime information for debugging and diagnostics.
    /// </summary>
    /// <returns>Runtime information about the SharpQLite library.</returns>
    public static SharpQLiteRuntimeInfo GetRuntimeInfo()
    {
        return new SharpQLiteRuntimeInfo
        {
            Version = Version,
            SQLiteVersion = SQLiteVersion,
            SupportsNativeAOT = SupportsNativeAOT,
            SupportsHardwareAcceleration = SupportsHardwareAcceleration,
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture,
            OSDescription = RuntimeInformation.OSDescription,
            RuntimeVersion = Environment.Version
        };
    }
}