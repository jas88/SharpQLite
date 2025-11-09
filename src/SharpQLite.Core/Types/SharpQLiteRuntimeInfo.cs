using System;
using System.Runtime.InteropServices;
using SharpQLite.Compatibility;

namespace SharpQLite.Core.Types;

/// <summary>
/// Runtime information about the SharpQLite library.
/// </summary>
public sealed class SharpQLiteRuntimeInfo
{
    /// <summary>
    /// Gets the SharpQLite library version.
    /// </summary>
    public Version Version { get; }

    /// <summary>
    /// Gets the SQLite version this implementation is based on.
    /// </summary>
    public string SQLiteVersion { get; }

    /// <summary>
    /// Gets whether Native AOT is supported.
    /// </summary>
    public bool SupportsNativeAOT { get; }

    /// <summary>
    /// Gets whether hardware acceleration is supported.
    /// </summary>
    public bool SupportsHardwareAcceleration { get; }

    /// <summary>
    /// Gets the current process architecture.
    /// </summary>
    public Architecture ProcessArchitecture { get; }

    /// <summary>
    /// Gets the OS description.
    /// </summary>
    public string OSDescription { get; }

    /// <summary>
    /// Gets the .NET runtime version.
    /// </summary>
    public Version RuntimeVersion { get; }

    /// <summary>
    /// Initializes a new instance of SharpQLiteRuntimeInfo
    /// </summary>
    public SharpQLiteRuntimeInfo(
        Version version,
        string sqliteVersion,
        bool supportsNativeAOT,
        bool supportsHardwareAcceleration,
        Architecture processArchitecture,
        string osDescription,
        Version runtimeVersion)
    {
        Version = version ?? throw new ArgumentNullException(nameof(version));
        SQLiteVersion = sqliteVersion ?? throw new ArgumentNullException(nameof(sqliteVersion));
        SupportsNativeAOT = supportsNativeAOT;
        SupportsHardwareAcceleration = supportsHardwareAcceleration;
        ProcessArchitecture = processArchitecture;
        OSDescription = osDescription ?? throw new ArgumentNullException(nameof(osDescription));
        RuntimeVersion = runtimeVersion ?? throw new ArgumentNullException(nameof(runtimeVersion));
    }

    /// <summary>
    /// Creates a copy with updated version
    /// </summary>
    public SharpQLiteRuntimeInfo WithVersion(Version newVersion) =>
        new(newVersion, SQLiteVersion, SupportsNativeAOT, SupportsHardwareAcceleration,
            ProcessArchitecture, OSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated SQLite version
    /// </summary>
    public SharpQLiteRuntimeInfo WithSQLiteVersion(string newSQLiteVersion) =>
        new(Version, newSQLiteVersion, SupportsNativeAOT, SupportsHardwareAcceleration,
            ProcessArchitecture, OSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated Native AOT support
    /// </summary>
    public SharpQLiteRuntimeInfo WithNativeAOTSupport(bool newSupportsNativeAOT) =>
        new(Version, SQLiteVersion, newSupportsNativeAOT, SupportsHardwareAcceleration,
            ProcessArchitecture, OSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated hardware acceleration support
    /// </summary>
    public SharpQLiteRuntimeInfo WithHardwareAccelerationSupport(bool newSupportsHardwareAcceleration) =>
        new(Version, SQLiteVersion, SupportsNativeAOT, newSupportsHardwareAcceleration,
            ProcessArchitecture, OSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated process architecture
    /// </summary>
    public SharpQLiteRuntimeInfo WithProcessArchitecture(Architecture newProcessArchitecture) =>
        new(Version, SQLiteVersion, SupportsNativeAOT, SupportsHardwareAcceleration,
            newProcessArchitecture, OSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated OS description
    /// </summary>
    public SharpQLiteRuntimeInfo WithOSDescription(string newOSDescription) =>
        new(Version, SQLiteVersion, SupportsNativeAOT, SupportsHardwareAcceleration,
            ProcessArchitecture, newOSDescription, RuntimeVersion);

    /// <summary>
    /// Creates a copy with updated runtime version
    /// </summary>
    public SharpQLiteRuntimeInfo WithRuntimeVersion(Version newRuntimeVersion) =>
        new(Version, SQLiteVersion, SupportsNativeAOT, SupportsHardwareAcceleration,
            ProcessArchitecture, OSDescription, newRuntimeVersion);

    /// <summary>
    /// Returns a string representation of the runtime information.
    /// </summary>
    public override string ToString()
    {
        return $"SharpQLite {Version} (SQLite {SQLiteVersion}) - {ProcessArchitecture} on {OSDescription} (.NET {RuntimeVersion})";
    }
}