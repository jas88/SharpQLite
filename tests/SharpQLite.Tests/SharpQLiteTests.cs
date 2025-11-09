namespace SharpQLite.Tests;

/// <summary>
/// Basic tests for SharpQLite library initialization and runtime information.
/// </summary>
public class SharpQLiteTests
{
    private readonly ITestOutputHelper _output;

    public SharpQLiteTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Version_ShouldReturnValidVersion()
    {
        // Act
        var version = SharpQLite.Version;

        // Assert
        version.Should().NotBeNull();
        version.Major.Should().BeGreaterOrEqualTo(1);
        version.Minor.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public void SQLiteVersion_ShouldReturnValidVersionString()
    {
        // Act
        var sqliteVersion = SharpQLite.SQLiteVersion;

        // Assert
        sqliteVersion.Should().NotBeNullOrEmpty();
        sqliteVersion.Should().MatchRegex(@"^\d+\.\d+\.\d+(\.\d+)?$");
    }

    [Fact]
    public void SupportsNativeAOT_ShouldReturnBoolean()
    {
        // Act
        var supportsNativeAOT = SharpQLite.SupportsNativeAOT;

        // Assert
        supportsNativeAOT.Should().BeOfType<bool>();
    }

    [Fact]
    public void SupportsHardwareAcceleration_ShouldReturnBoolean()
    {
        // Act
        var supportsHardwareAcceleration = SharpQLite.SupportsHardwareAcceleration;

        // Assert
        supportsHardwareAcceleration.Should().BeOfType<bool>();
    }

    [Fact]
    public void Initialize_ShouldNotThrow()
    {
        // Act & Assert
        SharpQLite.Invoking(s => s.Initialize())
            .Should().NotThrow();
    }

    [Fact]
    public void Initialize_WithConfiguration_ShouldNotThrow()
    {
        // Arrange
        var configuration = SharpQLiteConfiguration.Default;

        // Act & Assert
        SharpQLite.Invoking(s => s.Initialize(configuration))
            .Should().NotThrow();
    }

    [Fact]
    public void Initialize_WithNullConfiguration_ShouldThrowArgumentNullException()
    {
        // Act & Assert
        SharpQLite.Invoking(s => s.Initialize(null!))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void GetRuntimeInfo_ShouldReturnValidInfo()
    {
        // Act
        var runtimeInfo = SharpQLite.GetRuntimeInfo();

        // Assert
        runtimeInfo.Should().NotBeNull();
        runtimeInfo.Version.Should().Be(SharpQLite.Version);
        runtimeInfo.SQLiteVersion.Should().Be(SharpQLite.SQLiteVersion);
        runtimeInfo.SupportsNativeAOT.Should().Be(SharpQLite.SupportsNativeAOT);
        runtimeInfo.SupportsHardwareAcceleration.Should().Be(SharpQLite.SupportsHardwareAcceleration);
        runtimeInfo.OSDescription.Should().NotBeNullOrEmpty();
        runtimeInfo.RuntimeVersion.Should().NotBeNull();

        // Log the runtime info for debugging
        _output.WriteLine(runtimeInfo.ToString());
    }

    [Fact]
    public void RuntimeInfo_ToString_ShouldReturnValidString()
    {
        // Arrange
        var runtimeInfo = SharpQLite.GetRuntimeInfo();

        // Act
        var result = runtimeInfo.ToString();

        // Assert
        result.Should().NotBeNullOrEmpty();
        result.Should().Contain("SharpQLite");
        result.Should().Contain("SQLite");
        result.Should().Contain(".NET");
    }
}