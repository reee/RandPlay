using RandPlay.Core;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class AppPathsTests : IDisposable
{
    private const string ApplicationName = "randplay-tests";

    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Resolve_WithOverride_PutsAllFilesInTheOverriddenDirectory()
    {
        string overrideDirectory = Path.Combine(_directory.Root, "override");

        AppPaths paths = AppPaths.Resolve(ApplicationName, overrideDirectory, _directory.Root);

        Assert.Equal(DataLocationKind.Overridden, paths.Kind);
        Assert.False(paths.IsPortable);
        Assert.Equal(Path.Combine(overrideDirectory, AppPaths.SettingsFileName), paths.SettingsFilePath);
        Assert.Equal(Path.Combine(overrideDirectory, AppPaths.IndexFileName), paths.IndexPath);
        Assert.Equal(Path.Combine(overrideDirectory, AppPaths.CrashLogFileName), paths.CrashLogPath);
    }

    [Fact]
    public void Resolve_WithPortableMarker_UsesDataSubdirectoryNextToExecutable()
    {
        string executableDirectory = Path.Combine(_directory.Root, "app");
        Directory.CreateDirectory(executableDirectory);
        File.WriteAllText(Path.Combine(executableDirectory, AppPaths.PortableMarkerFileName), string.Empty);

        AppPaths paths = AppPaths.Resolve(ApplicationName, null, executableDirectory);

        Assert.Equal(DataLocationKind.Portable, paths.Kind);
        Assert.True(paths.IsPortable);
        Assert.Equal(
            Path.Combine(executableDirectory, "data", AppPaths.SettingsFileName),
            paths.SettingsFilePath);
        Assert.Equal(
            Path.Combine(executableDirectory, "data", AppPaths.IndexFileName),
            paths.IndexPath);
    }

    [Fact]
    public void Resolve_WithoutMarker_UsesNamedSubdirectoriesOfThePlatformDataFolders()
    {
        AppPaths paths = AppPaths.Resolve(ApplicationName, null, _directory.Root);

        Assert.Equal(DataLocationKind.Default, paths.Kind);
        Assert.False(paths.IsPortable);
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ApplicationName),
            paths.SettingsDirectory);
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ApplicationName),
            paths.IndexDirectory);
    }

    [Fact]
    public void Override_TakesPrecedenceOverPortableMarker()
    {
        string executableDirectory = Path.Combine(_directory.Root, "app");
        Directory.CreateDirectory(executableDirectory);
        File.WriteAllText(Path.Combine(executableDirectory, AppPaths.PortableMarkerFileName), string.Empty);
        string overrideDirectory = Path.Combine(_directory.Root, "override");

        AppPaths paths = AppPaths.Resolve(ApplicationName, overrideDirectory, executableDirectory);

        Assert.Equal(DataLocationKind.Overridden, paths.Kind);
        Assert.Equal(overrideDirectory, paths.SettingsDirectory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankOverride_IsIgnored(string? overrideDirectory)
    {
        AppPaths paths = AppPaths.Resolve(ApplicationName, overrideDirectory, _directory.Root);

        Assert.Equal(DataLocationKind.Default, paths.Kind);
    }

    [Fact]
    public void BlankApplicationName_Throws()
    {
        Assert.Throws<ArgumentException>(() => AppPaths.Resolve(" "));
    }
}
